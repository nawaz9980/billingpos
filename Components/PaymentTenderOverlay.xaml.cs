using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickPos.Components;

public class PaymentResult
{
    public string TenderType { get; set; } = "Cash";
    public decimal AmountDue { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public decimal AdvanceApplied { get; set; }
    public string Rrn { get; set; } = string.Empty;
    public bool ShouldPrint { get; set; } = true;
}

public partial class PaymentTenderOverlay : UserControl
{
    private decimal _totalDue;
    private decimal _advanceCredit;
    private bool _returnMode;
    private readonly SolidColorBrush _redBrush = new(Color.FromRgb(239, 68, 68));
    private readonly SolidColorBrush _greenBrush = new(Color.FromRgb(34, 197, 94));

    public event Action<PaymentResult>? PaymentConfirmed;
    public event Action? CancelRequested;

    public PaymentTenderOverlay()
    {
        InitializeComponent();
    }

    public void Show(string billNo, decimal totalDue, int itemCount, string initialTendered = "", bool returnMode = false, decimal advanceCredit = 0m)
    {
        _totalDue = totalDue;
        _advanceCredit = returnMode ? 0m : Math.Min(Math.Max(0m, advanceCredit), totalDue);
        _returnMode = returnMode;

        // Toggle UPI & Debit Card visibility (Return mode shows only Cash and RRN)
        var extraVis = returnMode ? Visibility.Collapsed : Visibility.Visible;
        var extraHeight = returnMode ? new GridLength(0) : new GridLength(38);
        RowDefUpi.Height = extraHeight;
        RowDefDebitCard.Height = extraHeight;
        CellUpiLabel.Visibility = extraVis;
        CellUpiInput.Visibility = extraVis;
        CellDebitLabel.Visibility = extraVis;
        CellDebitInput.Visibility = extraVis;
        LblRrn.Text = returnMode ? "B. RRN" : "D. RRN";

        TxtSummaryTotal.Text = totalDue.ToString("F2");
        if (TxtSummaryAdvance != null) TxtSummaryAdvance.Text = _advanceCredit.ToString("F2");
        TxtCash.Text = string.Empty;
        TxtUpi.Text = string.Empty;
        TxtDebitCard.Text = string.Empty;
        TxtRrn.Text = string.Empty;

        RecalculateTotals();

        Visibility = Visibility.Visible;
        TxtCash.Focus();
        Dispatcher.InvokeAsync(() => TxtCash.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
    }

    private void Amount_TextChanged(object sender, TextChangedEventArgs e)
    {
        RecalculateTotals();
    }

    private void RecalculateTotals()
    {
        if (TxtSummaryTendered == null || TxtSummaryBalance == null) return;

        decimal.TryParse(TxtCash?.Text, out decimal cash);
        decimal.TryParse(TxtUpi?.Text, out decimal upi);
        decimal.TryParse(TxtDebitCard?.Text, out decimal debitCard);

        decimal totalTendered = cash + upi + debitCard;
        TxtSummaryTendered.Text = totalTendered.ToString("F2");

        decimal netPayable = Math.Max(0m, _totalDue - _advanceCredit);
        decimal balance = netPayable - totalTendered;
        if (balance < 0m)
        {
            if (LblSummaryBalance != null) LblSummaryBalance.Text = "Change";
            TxtSummaryBalance.Foreground = _greenBrush;
            TxtSummaryBalance.Text = Math.Abs(balance).ToString("F2");
        }
        else if (balance == 0m)
        {
            if (LblSummaryBalance != null) LblSummaryBalance.Text = "Balance";
            TxtSummaryBalance.Foreground = _greenBrush;
            TxtSummaryBalance.Text = "0.00";
        }
        else
        {
            if (LblSummaryBalance != null) LblSummaryBalance.Text = "Balance";
            TxtSummaryBalance.Foreground = _redBrush;
            TxtSummaryBalance.Text = balance.ToString("F2");
        }
    }

    private void ConfirmPayment(bool shouldPrint)
    {
        decimal.TryParse(TxtCash?.Text, out decimal cash);
        decimal.TryParse(TxtUpi?.Text, out decimal upi);
        decimal.TryParse(TxtDebitCard?.Text, out decimal debitCard);

        decimal netPayable = Math.Max(0m, _totalDue - _advanceCredit);
        decimal totalTendered = cash + upi + debitCard;
        decimal change = totalTendered > netPayable ? totalTendered - netPayable : 0m;

        // Build tender mode (supports single and split-bill combinations)
        var modes = new System.Collections.Generic.List<string>();
        if (cash > 0m) modes.Add("Cash");
        if (upi > 0m) modes.Add("UPI");
        if (debitCard > 0m) modes.Add("Debit Card");

        string mode = modes.Count > 0
            ? string.Join(" + ", modes)
            : (_advanceCredit > 0m && netPayable == 0m ? "Credit Note" : "Cash");

        var result = new PaymentResult
        {
            TenderType = mode,
            AmountDue = _totalDue,
            Tendered = totalTendered,
            Change = change,
            AdvanceApplied = _advanceCredit,
            Rrn = TxtRrn?.Text.Trim() ?? string.Empty,
            ShouldPrint = shouldPrint
        };

        Hide();
        PaymentConfirmed?.Invoke(result);
    }

    private void SaveWithPrint_Click(object sender, RoutedEventArgs e)
    {
        ConfirmPayment(shouldPrint: true);
    }

    private void SaveNoPrint_Click(object sender, RoutedEventArgs e)
    {
        ConfirmPayment(shouldPrint: false);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        CancelRequested?.Invoke();
    }

    private decimal GetMaxAllowedForField(TextBox tb)
    {
        decimal netPayable = Math.Max(0m, _totalDue - _advanceCredit);
        decimal.TryParse(TxtCash?.Text, out decimal cashVal);
        decimal.TryParse(TxtUpi?.Text, out decimal upiVal);
        decimal.TryParse(TxtDebitCard?.Text, out decimal cardVal);

        if (tb == TxtUpi)
            return Math.Max(0m, netPayable - cashVal - cardVal);
        if (tb == TxtDebitCard)
            return Math.Max(0m, netPayable - cashVal - upiVal);

        return decimal.MaxValue;
    }

    private static string BuildCandidateText(TextBox tb, string inserted)
    {
        int start = tb.SelectionStart;
        int len = tb.SelectionLength;
        return tb.Text[..start] + inserted + tb.Text[(start + len)..];
    }

    private void DecimalInput_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox tb) return;
        foreach (char c in e.Text)
        {
            if (char.IsDigit(c)) continue;
            if (c == '.' && (!tb.Text.Contains('.') || tb.SelectedText.Contains('.'))) continue;
            e.Handled = true;
            return;
        }

        if (tb == TxtUpi || tb == TxtDebitCard)
        {
            string candidate = BuildCandidateText(tb, e.Text);
            if (decimal.TryParse(candidate, out decimal val) && val > GetMaxAllowedForField(tb))
            {
                e.Handled = true;
            }
        }
    }

    private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        foreach (char c in e.Text)
        {
            if (!char.IsDigit(c))
            {
                e.Handled = true;
                return;
            }
        }
    }

    private void DecimalInput_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.Text) ||
            e.DataObject.GetData(DataFormats.Text) is not string text ||
            !decimal.TryParse(text, out decimal val) || val < 0)
        {
            e.CancelCommand();
            return;
        }

        if (sender is TextBox tb && (tb == TxtUpi || tb == TxtDebitCard))
        {
            string candidate = BuildCandidateText(tb, text);
            if (decimal.TryParse(candidate, out decimal candVal) && candVal > GetMaxAllowedForField(tb))
                e.CancelCommand();
        }
    }

    private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.Text) ||
            e.DataObject.GetData(DataFormats.Text) is not string text)
        {
            e.CancelCommand();
            return;
        }

        foreach (char c in text)
        {
            if (!char.IsDigit(c))
            {
                e.CancelCommand();
                return;
            }
        }
    }

    private void TenderInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            BtnSave.Focus();
        }
        else if (e.Key == Key.Down || e.Key == Key.Up)
        {
            e.Handled = true;
            TextBox[] fields = _returnMode
                ? [TxtCash, TxtRrn]
                : [TxtCash, TxtUpi, TxtDebitCard, TxtRrn];
            int idx = Array.IndexOf(fields, sender as TextBox);
            if (idx >= 0)
            {
                int nextIdx = e.Key == Key.Down
                    ? (idx + 1) % fields.Length
                    : (idx - 1 + fields.Length) % fields.Length;
                fields[nextIdx].Focus();
                fields[nextIdx].SelectAll();
            }
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel_Click(sender, e);
        }
    }
}
