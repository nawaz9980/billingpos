using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickPos.Components;

public partial class ExitConfirmOverlay : UserControl
{
    public event Action? ExitConfirmed;
    public event Action? CancelRequested;

    public ExitConfirmOverlay()
    {
        InitializeComponent();
    }

    public void Show()
    {
        Visibility = Visibility.Visible;
        Dispatcher.InvokeAsync(() => BtnCancel.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
    }

    private void ConfirmExit_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ExitConfirmed?.Invoke();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        CancelRequested?.Invoke();
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel_Click(sender, e);
        }
        else if (e.Key == Key.Left || e.Key == Key.Right)
        {
            e.Handled = true;
            if (BtnCancel.IsKeyboardFocused)
                BtnConfirmExit.Focus();
            else
                BtnCancel.Focus();
        }
    }
}
