using System.Windows;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.ViewModels;

namespace ZainAlShamGym.Views;

public partial class ReEnrollFingerprintWindow : Window
{
    public ReEnrollFingerprintWindow(ReEnrollFingerprintViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;

        ViewModel.RequestClose = result =>
        {
            try
            {
                DialogResult = result;
            }
            catch (InvalidOperationException)
            {
                Close();
            }
        };
    }

    public ReEnrollFingerprintViewModel ViewModel { get; }

    public void Initialize(Member member) => ViewModel.Initialize(member);

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.Cleanup();
        base.OnClosed(e);
    }
}
