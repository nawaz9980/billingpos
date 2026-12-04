using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Data.Sqlite;
using QuickPos.Components;
using QuickPos.Services;

namespace QuickPos.Screens;

public partial class CustomerMasterScreen : UserControl
{
    public event EventHandler? CloseRequested;

    private int _editingId;
    private string _editingCode = string.Empty;

    public CustomerMasterScreen()
    {
        InitializeComponent();

        CustLookupOverlay.CustomerSelected += LoadForEdit;
        CustLookupOverlay.CloseRequested += () => TxtName.Focus();
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateCount();
        if (_editingId == 0)
            ResetForm();
        else
            TxtName.Focus();
    }

    private void UpdateCount()
    {
        int count = DatabaseService.GetCustomers().Count;
        TxtTotalCount.Text = $"Total Customers: {count}";
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CustLookupOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CustLookupOverlay.Hide();
                TxtName.Focus();
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.F1:
                Help_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F3:
                New_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F4:
            case Key.F5:
                EditPick_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F6:
                Save_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F7:
                Clear_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F10:
                Delete_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F12:
                CloseRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
            case Key.Enter:
                if (HandleEnterNavigation())
                    e.Handled = true;
                break;
        }
    }

    private bool HandleEnterNavigation()
    {
        var focused = Keyboard.FocusedElement as DependencyObject;
        if (focused == null) return false;

        if (IsInside(focused, TxtName)) { TxtPhone.Focus(); return true; }
        if (IsInside(focused, TxtPhone))
        {
            MainTabs.SelectedIndex = 1;
            Dispatcher.InvokeAsync(() => TxtGstNo.Focus());
            return true;
        }
        if (IsInside(focused, TxtGstNo)) { TxtPanNo.Focus(); return true; }

        return false;
    }

    private static bool IsInside(DependencyObject element, DependencyObject target)
    {
        while (element != null)
        {
            if (ReferenceEquals(element, target)) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }

    private void ResetForm()
    {
        _editingId = 0;
        _editingCode = string.Empty;
        MainTabs.SelectedIndex = 0;

        TxtCode.Text = "(Auto-generated on Save)";
        TxtName.Text = string.Empty;
        TxtPhone.Text = string.Empty;
        TxtGstNo.Text = string.Empty;
        TxtPanNo.Text = string.Empty;

        ModeBanner.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F46E5"));
        TxtModeBanner.Text = "(Mode - new) : Creating new record";
        BtnDelete.IsEnabled = false;
        TxtName.Focus();
    }

    private void LoadForEdit(CustomerRecord c)
    {
        _editingId = c.Id;
        _editingCode = c.CustCode;
        MainTabs.SelectedIndex = 0;

        TxtCode.Text = c.CustCode;
        TxtName.Text = c.Name;
        TxtPhone.Text = c.Phone;
        TxtGstNo.Text = c.GstNo;
        TxtPanNo.Text = c.PanNo;

        ModeBanner.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
        TxtModeBanner.Text = $"(Mode - edit) : Editing {c.CustCode} - {c.Name}";
        BtnDelete.IsEnabled = true;
        TxtName.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtName.Text.Trim();
        string phone = TxtPhone.Text.Trim();

        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(phone))
        {
            MessageBox.Show("Please enter required fields: * Name and * Mobile.", "Customer Master",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            MainTabs.SelectedIndex = 0;
            if (string.IsNullOrEmpty(name)) TxtName.Focus(); else TxtPhone.Focus();
            return;
        }

        bool isEdit = _editingId > 0;
        string code = isEdit ? _editingCode : DatabaseService.GetNextCustomerCode();

        string summary =
            $"Code: {code}\n" +
            $"Name: {name}\n" +
            $"Mobile: {phone}\n" +
            $"GSTIN: {(string.IsNullOrWhiteSpace(TxtGstNo.Text) ? "-" : TxtGstNo.Text.Trim())}\n" +
            $"PAN: {(string.IsNullOrWhiteSpace(TxtPanNo.Text) ? "-" : TxtPanNo.Text.Trim())}";

        var confirm = MessageBox.Show(
            $"{(isEdit ? "Confirm updating customer:" : "Confirm saving new customer:")}\n\n{summary}",
            "Confirm Customer Details",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        var record = new CustomerRecord
        {
            Id = _editingId,
            CustCode = code,
            Name = name,
            Phone = phone,
            GstNo = TxtGstNo.Text,
            PanNo = TxtPanNo.Text
        };

        try
        {
            DatabaseService.SaveCustomerMaster(record);
            ResetForm();
            UpdateCount();
            MessageBox.Show(
                isEdit
                    ? $"Customer {code} ({name}) updated successfully."
                    : $"Customer {code} ({name}) created successfully.",
                "Customer Master",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            MessageBox.Show($"Mobile number '{phone}' already exists.",
                "Customer Master", MessageBoxButton.OK, MessageBoxImage.Warning);
            MainTabs.SelectedIndex = 0;
            TxtPhone.Focus();
        }
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Customer Master Shortcuts:\n" +
            "• Enter : Move to next field\n" +
            "• F3 : New record\n" +
            "• F4 / F5 : View & Pick existing customer to Edit\n" +
            "• F6 : Save customer (auto-generates Code)\n" +
            "• F7 : Clear form\n" +
            "• F10 : Delete (in Edit mode)\n" +
            "• F12 : Close",
            "Customer Master - Help", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void New_Click(object sender, RoutedEventArgs e) => ResetForm();
    private void Clear_Click(object sender, RoutedEventArgs e) => ResetForm();
    private void EditPick_Click(object sender, RoutedEventArgs e) => CustLookupOverlay.Show();

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_editingId <= 0) return;

        string custName = TxtName.Text.Trim();
        if (DatabaseService.CustomerHasTransactions(_editingCode, custName))
        {
            MessageBox.Show(
                $"Cannot delete customer '{custName}' ({_editingCode}) because bill transactions exist for this customer.",
                "Delete Not Allowed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var res = MessageBox.Show($"Delete customer '{custName}' ({_editingCode})?",
            "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        DatabaseService.DeleteCustomer(_editingId);
        ResetForm();
        UpdateCount();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }
}
