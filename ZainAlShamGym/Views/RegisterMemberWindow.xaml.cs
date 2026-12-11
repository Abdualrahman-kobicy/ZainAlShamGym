using System.Windows;
using ZainAlShamGym.ViewModels;

namespace ZainAlShamGym.Views;

public partial class RegisterMemberWindow : Window
{
    public RegisterMemberWindow(RegisterMemberViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;

        ViewModel.RequestClose = dialogResult =>
        {
            try
            {
                DialogResult = dialogResult;
            }
            catch (InvalidOperationException)
            {
                Close();
            }
        };

        Loaded += (_, _) => FullNameTextBox.Focus();
    }

    public RegisterMemberViewModel ViewModel { get; }

    public Task InitializeEnrollmentAsync(
        byte[]? initialTapTemplate,
        byte[]? initialImage,
        int imageWidth,
        int imageHeight) =>
        ViewModel.InitializeAsync(initialTapTemplate, initialImage, imageWidth, imageHeight);

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.Cleanup();
        base.OnClosed(e);
    }
}
