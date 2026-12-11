using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ZainAlShamGym.Helpers;

public static class DatePickerSafeBindingHelper
{
    public static readonly DependencyProperty EnableSafeDateProperty =
        DependencyProperty.RegisterAttached(
            "EnableSafeDate",
            typeof(bool),
            typeof(DatePickerSafeBindingHelper),
            new PropertyMetadata(false, OnEnableSafeDateChanged));

    private static readonly DependencyProperty LastValidDateProperty =
        DependencyProperty.RegisterAttached(
            "LastValidDate",
            typeof(DateTime?),
            typeof(DatePickerSafeBindingHelper),
            new PropertyMetadata(null));

    private static readonly DependencyProperty IsRestoringProperty =
        DependencyProperty.RegisterAttached(
            "IsRestoring",
            typeof(bool),
            typeof(DatePickerSafeBindingHelper),
            new PropertyMetadata(false));

    public static bool GetEnableSafeDate(DependencyObject obj) =>
        (bool)obj.GetValue(EnableSafeDateProperty);

    public static void SetEnableSafeDate(DependencyObject obj, bool value) =>
        obj.SetValue(EnableSafeDateProperty, value);

    private static void OnEnableSafeDateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DatePicker datePicker)
        {
            return;
        }

        if (e.NewValue is true)
        {
            if (datePicker.SelectedDate.HasValue)
            {
                datePicker.SetValue(LastValidDateProperty, datePicker.SelectedDate.Value);
            }

            datePicker.Loaded += OnLoaded;
            datePicker.SelectedDateChanged += OnSelectedDateChanged;
            datePicker.DateValidationError += OnDateValidationError;
            datePicker.LostKeyboardFocus += OnLostKeyboardFocus;
        }
        else
        {
            datePicker.Loaded -= OnLoaded;
            datePicker.SelectedDateChanged -= OnSelectedDateChanged;
            datePicker.DateValidationError -= OnDateValidationError;
            datePicker.LostKeyboardFocus -= OnLostKeyboardFocus;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is DatePicker datePicker && datePicker.SelectedDate.HasValue)
        {
            datePicker.SetValue(LastValidDateProperty, datePicker.SelectedDate.Value);
        }
    }

    private static void OnSelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not DatePicker datePicker)
        {
            return;
        }

        if ((bool)datePicker.GetValue(IsRestoringProperty))
        {
            return;
        }

        if (datePicker.SelectedDate.HasValue)
        {
            datePicker.SetValue(LastValidDateProperty, datePicker.SelectedDate.Value);
        }
        else
        {
            ScheduleRestoreLastValidDate(datePicker);
        }
    }

    private static void OnDateValidationError(object? sender, DatePickerDateValidationErrorEventArgs e)
    {
        e.ThrowException = false;
        if (sender is DatePicker datePicker)
        {
            ScheduleRestoreLastValidDate(datePicker);
        }
    }

    private static void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not DatePicker datePicker)
        {
            return;
        }

        if (datePicker.IsKeyboardFocusWithin)
        {
            return;
        }

        if (!datePicker.SelectedDate.HasValue || string.IsNullOrWhiteSpace(datePicker.Text))
        {
            ScheduleRestoreLastValidDate(datePicker);
        }
    }

    private static void ScheduleRestoreLastValidDate(DatePicker datePicker)
    {
        var fallback = (datePicker.GetValue(LastValidDateProperty) as DateTime?) ?? DateTime.Today;

        _ = datePicker.Dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() =>
            {
                if ((bool)datePicker.GetValue(IsRestoringProperty))
                {
                    return;
                }

                datePicker.SetValue(IsRestoringProperty, true);
                try
                {
                    var restoreTarget = (datePicker.GetValue(LastValidDateProperty) as DateTime?) ?? fallback;
                    datePicker.SelectedDate = null;
                    datePicker.SelectedDate = restoreTarget;
                    datePicker.GetBindingExpression(DatePicker.SelectedDateProperty)?.UpdateSource();
                }
                finally
                {
                    datePicker.SetValue(IsRestoringProperty, false);
                }
            }));
    }
}
