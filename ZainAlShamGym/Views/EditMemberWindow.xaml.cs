using System.Windows;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.ViewModels;

namespace ZainAlShamGym.Views;

public partial class EditMemberWindow : Window
{
    public EditMemberWindow(EditMemberViewModel viewModel)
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

        Loaded += (_, _) => FullNameBox.Focus();
    }

    public EditMemberViewModel ViewModel { get; }

    public Task InitializeAsync(Member member) => ViewModel.InitializeAsync(member);
}
