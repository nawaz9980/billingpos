using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickPos.Services;

namespace QuickPos.Screens;

public partial class SalesReportScreen : UserControl
{
    public event EventHandler? CloseRequested;

    public SalesReportScreen()
    {
        InitializeComponent();
        DpFromDate.SelectedDate = DateTime.Today;
    }

    public void RefreshData()
    {
        DateTime dt = DpFromDate.SelectedDate ?? DateTime.Today;
        var s = DatabaseService.GetSalesReportSummary(dt);

        TxtTodaySales.Text = s.TodaySales.ToString("N2");
        TxtMonthSales.Text = s.MonthSales.ToString("N2");
        LblCashReceived.Text = $"Cash Received(Cust)-as on {s.ReportDateText}";
        TxtCashReceived.Text = s.CashReceived.ToString("N2");
        LblReceivable.Text = $"Receivable(Cr.Cust)-as on {s.ReportDateText}";
        TxtReceivable.Text = s.ReceivableCredit.ToString("N2");
        TxtSalesReturn.Text = s.SalesReturn.ToString("N2");
        TxtReturnAdjusted.Text = s.ReturnAdjusted.ToString("N2");
        TxtCancelledBills.Text = s.CancelledBillsCount.ToString("N2");
        TxtBillsSold.Text = s.BillsSoldCount.ToString("N2");
        TxtNetSales.Text = s.NetSales.ToString("N2");
        TxtMargin.Text = s.MarginOnNetSale.ToString("N2");

        TxtCashLocal.Text = s.CashLocal.ToString("N2");
        TxtCashTotal.Text = s.CashLocal.ToString("N2");
        TxtWalletLocal.Text = s.WalletLocal.ToString("N2");
        TxtWalletTotal.Text = s.WalletLocal.ToString("N2");
        TxtDueLocal.Text = s.DueBillAmt.ToString("N2");
        TxtDueTotal.Text = s.DueBillAmt.ToString("N2");
        TxtReturnCashLocal.Text = s.SalesReturnCash.ToString("N2");
        TxtReturnCashTotal.Text = s.SalesReturnCash.ToString("N2");
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshData();
        Focus();
    }

    private void DpFromDate_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            RefreshData();
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape || e.Key == Key.F12)
        {
            e.Handled = true;
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
