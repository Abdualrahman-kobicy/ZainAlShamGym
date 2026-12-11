using System.Windows;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.ViewModels;

namespace ZainAlShamGym.Views;

public partial class RenewSubscriptionWindow : Window
{
    public RenewSubscriptionWindow(RenewSubscriptionViewModel viewModel)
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
    }

    public RenewSubscriptionViewModel ViewModel { get; }

    public Task InitializeAsync(Member member) => ViewModel.InitializeAsync(member);
}
