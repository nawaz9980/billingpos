using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickPos.Components;
using QuickPos.Services;

namespace QuickPos.Screens;

public class BillRow
{
    public bool IsBlank { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Item { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public int Qty { get; set; } = 1;
    public decimal DiscPct { get; set; }
    public decimal GstPct { get; set; } = 8m;
    public decimal AvailableStock { get; set; } = decimal.MaxValue;
    public decimal Amount => Math.Round((Rate * Qty) * (1 - DiscPct / 100m), 2);
    public string SalesMan { get; set; } = "Nawaz";
}

public class BillSession
{
    public int Id { get; set; } = 1;
    public string BillNo => Id.ToString();
    public ObservableCollection<BillRow> Items { get; set; } = [];
    public string TenderedText { get; set; } = "0.00";
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public bool IsHold { get; set; }
}

public partial class SalesBillScreen : UserControl
{
    private readonly List<BillSession> _openBills = [];
    private BillSession _activeBill = null!;
    private const decimal GstRate = 0.08m;

    public event EventHandler? CloseRequested;
    public event EventHandler? ReturnRequested;

    public int OpenBillsCount => _openBills.Count;
    public int ActiveBillIndex => _openBills.IndexOf(_activeBill);

    public void ActivateBillByIndex(int index)
    {
        if (index >= 0 && index < _openBills.Count)
        {
            SwitchToBill(_openBills[index]);
        }
    }

    private bool _isInitialized = false;

    public SalesBillScreen()
    {
        InitializeComponent();
        TxtBillDate.Text = DateTime.Now.ToString("dd/MM/yyyy");

        // Start with initial Bill #1
        var firstBill = new BillSession { Id = 1 };
        _openBills.Add(firstBill);
        _activeBill = firstBill;
        GridBillItems.ItemsSource = _activeBill.Items;

        // Wire Product Lookup Overlay
        ProductOverlay.ProductSelected += OnProductSelectedFromOverlay;
        ProductOverlay.CloseRequested += () => TxtBarcodeEntry.Focus();

        // Wire Payment Tender Overlay
        TenderOverlay.PaymentConfirmed += OnPaymentConfirmed;
        TenderOverlay.CancelRequested += () => TxtBarcodeEntry.Focus();

        // Wire View Bills Overlay
        BillsOverlay.CloseRequested += () => TxtBarcodeEntry.Focus();

        // Wire Customer Lookup Overlay
        CustomerOverlay.CustomerSelected += OnCustomerSelectedFromOverlay;
        CustomerOverlay.CloseRequested += () => TxtCustomerPhone.Focus();
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized)
        {
            _isInitialized = true;
            DatabaseService.EnsureInitialized();
            _activeBill.Id = DatabaseService.GetNextSalesBillNumber();
            if (TxtBillNo != null) TxtBillNo.Text = _activeBill.BillNo;
        }
        UpdateHeldIndicator();
        EnsureTrailingBlankRow();
        CalculateTotals();

        if (string.IsNullOrWhiteSpace(TxtCustomerPhone.Text))
            TxtCustomerPhone.Focus();
        else
            TxtBarcodeEntry.Focus();
    }

    // ════════════════════ HOLD BILL & MULTI-BILL LOGIC ════════════════════

    private void HoldBill_Click(object sender, RoutedEventArgs e)
    {
        // Rule 1: If current bill has no items, cannot hold
        if (!GetRealItems(_activeBill).Any())
        {
            MessageBox.Show(
                "Cannot hold an empty bill!\nPlease add at least one item before holding.",
                "Hold Bill - Empty",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            TxtBarcodeEntry.Focus();
            return;
        }

        // Rule 2: Only ONE empty sales bill is possible at any time!
        // If an empty bill already exists among open bills, switch to it instead of creating another.
        var existingEmptyBill = _openBills.FirstOrDefault(b => b != _activeBill && !GetRealItems(b).Any());
        if (existingEmptyBill != null)
        {
            _activeBill.IsHold = true;
            SwitchToBill(existingEmptyBill);

            MessageBox.Show(
                $"Current bill is placed on HOLD.\nSwitched to existing empty sales bill {existingEmptyBill.BillNo}.\n(Only 1 empty bill can exist at a time).",
                "Switched to Existing Empty Bill",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        // Mark current active bill as Held
        _activeBill.IsHold = true;

        // Create new empty bill session
        int nextId = _openBills.Max(b => b.Id) + 1;
        var newBill = new BillSession { Id = nextId, IsHold = false };
        _openBills.Add(newBill);

        // Switch to the fresh empty bill screen
        SwitchToBill(newBill);

        MessageBox.Show(
            $"Current bill is now on HOLD.\nFresh empty sales bill {_activeBill.BillNo} is open.\nPress the [Tab] key anytime to switch between bills.",
            "Bill Placed on Hold",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void SwitchToBill(BillSession target)
    {
        if (target == null || target == _activeBill) return;

        // Preserve current session's tendered & customer info
        if (TxtTendered != null) _activeBill.TenderedText = TxtTendered.Text;
        if (TxtCustomerPhone != null) _activeBill.CustomerPhone = TxtCustomerPhone.Text.Trim();
        if (TxtCustomerName != null) _activeBill.CustomerName = TxtCustomerName.Text.Trim();

        _activeBill = target;
        GridBillItems.ItemsSource = _activeBill.Items;

        if (TxtBillNo != null) TxtBillNo.Text = _activeBill.BillNo;
        if (TxtTendered != null) TxtTendered.Text = _activeBill.TenderedText;
        if (TxtCustomerPhone != null) TxtCustomerPhone.Text = _activeBill.CustomerPhone;
        if (TxtCustomerName != null) TxtCustomerName.Text = _activeBill.CustomerName;
        if (TxtCustomerStatus != null)
        {
            TxtCustomerStatus.Text = string.IsNullOrWhiteSpace(_activeBill.CustomerName)
                ? "Enter customer mobile & press Enter"
                : $"✔ Customer: {_activeBill.CustomerName}";
        }

        UpdateHeldIndicator();
        EnsureTrailingBlankRow();
        CalculateTotals();
        bool hasCustomer = !string.IsNullOrWhiteSpace(_activeBill.CustomerPhone) && !string.IsNullOrWhiteSpace(_activeBill.CustomerName);
        SetCustomerLocked(hasCustomer);
        if (!hasCustomer)
            TxtCustomerPhone?.Focus();
        else
            TxtBarcodeEntry?.Focus();
    }

    private bool IsCustomerLocked =>
        !string.IsNullOrWhiteSpace(_activeBill.CustomerPhone) &&
        !string.IsNullOrWhiteSpace(_activeBill.CustomerName);

    private void SetCustomerLocked(bool locked)
    {
        if (TxtCustomerPhone != null)
        {
            TxtCustomerPhone.IsReadOnly = locked;
            TxtCustomerPhone.IsHitTestVisible = !locked;
            TxtCustomerPhone.Focusable = !locked;
            TxtCustomerPhone.IsTabStop = !locked;
        }
        if (TxtCustomerName != null)
        {
            TxtCustomerName.IsReadOnly = locked;
            TxtCustomerName.IsHitTestVisible = !locked;
            TxtCustomerName.Focusable = !locked;
            TxtCustomerName.IsTabStop = !locked;
        }
        if (BtnCustomerLookup != null)
        {
            BtnCustomerLookup.IsEnabled = !locked;
        }
    }

    private void SwitchToNextBill()
    {
        if (_openBills.Count <= 1) return;

        int currentIndex = _openBills.IndexOf(_activeBill);
        int nextIndex = (currentIndex + 1) % _openBills.Count;
        SwitchToBill(_openBills[nextIndex]);
    }

    private void UpdateHeldIndicator()
    {
        if (HeldStatusBadge == null || RowHeldCount == null) return;

        int totalBills = _openBills.Count;
        if (totalBills > 1)
        {
            int currentIdx = _openBills.IndexOf(_activeBill) + 1;
            HeldStatusBadge.Visibility = Visibility.Visible;
            RowHeldCount.Visibility = Visibility.Visible;

            TxtHeldHint.Text = $"⏸️ {totalBills - 1} on Hold | Bill {currentIdx} of {totalBills} [Press Tab to switch]";
            TxtActiveBillCount.Text = $"{currentIdx} of {totalBills} (Tab)";
        }
        else
        {
            HeldStatusBadge.Visibility = Visibility.Collapsed;
            RowHeldCount.Visibility = Visibility.Collapsed;
            if (_activeBill != null)
            {
                _activeBill.IsHold = false;
            }
        }
    }

    private void HeldStatusBadge_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        SwitchToNextBill();
    }

    private void CloseBillSession(BillSession billToClose)
    {
        if (_openBills.Count <= 1)
        {
            ResetActiveBill();
            return;
        }

        _openBills.Remove(billToClose);

        if (_activeBill == billToClose)
        {
            SwitchToBill(_openBills.Last());
        }
        else
        {
            UpdateHeldIndicator();
        }
    }

    // ════════════════════ KEYBOARD TAB SWITCHING ════════════════════

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // If tender payment overlay is visible, let Esc close it
        if (TenderOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                TenderOverlay.Hide();
                TxtBarcodeEntry.Focus();
            }
            return;
        }

        // If product overlay is visible, let Esc close it
        if (ProductOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                ProductOverlay.Hide();
                TxtBarcodeEntry.Focus();
            }
            return;
        }

        // If customer overlay is visible, let Esc close it
        if (CustomerOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CustomerOverlay.Hide();
                TxtCustomerPhone.Focus();
            }
            return;
        }

        // If view bills overlay is visible, let Esc close it
        if (BillsOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                BillsOverlay.Hide();
                TxtBarcodeEntry.Focus();
            }
            return;
        }

        // Single Tab key cycles through open/held bills (when multiple bills are open)
        // Note: Ctrl+Tab is intentionally left unhandled so MainWindow cycles all app screens till HomePage!
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && _openBills.Count > 1)
        {
            e.Handled = true;
            SwitchToNextBill();
        }
        else if (e.Key == Key.F1)
        {
            e.Handled = true;
            OpenProductLookup();
        }
        else if (e.Key == Key.F3)
        {
            e.Handled = true;
            SalesReturn_Click(sender, e);
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            ViewBills_Click(sender, e);
        }
        else if (e.Key == Key.F10)
        {
            e.Handled = true;
            HoldBill_Click(sender, e);
        }
        else if (e.Key == Key.F11)
        {
            e.Handled = true;
            SelectCustomer_Click(sender, e);
        }
        else if (e.Key == Key.F2)
        {
            e.Handled = true;
            SaveAndPrint_Click(sender, e);
        }
        else if (e.Key == Key.F7)
        {
            e.Handled = true;
            ClearBill_Click(sender, e);
        }
        else if (e.Key == Key.F12)
        {
            e.Handled = true;
            CloseBill_Click(sender, e);
        }
    }

    // ════════════════════ DATA CALCULATIONS ════════════════════

    private static decimal ParseGstPct(string? gstText)
    {
        if (string.IsNullOrWhiteSpace(gstText)) return 0m;
        string cleaned = new string(gstText.Where(c => char.IsDigit(c) || c == '.').ToArray());
        return decimal.TryParse(cleaned, out decimal pct) ? pct : 0m;
    }

    private static IEnumerable<BillRow> GetRealItems(BillSession bill) =>
        bill.Items.Where(r => !r.IsBlank && !string.IsNullOrWhiteSpace(r.Code));

    private void EnsureTrailingBlankRow()
    {
        if (_activeBill == null) return;
        for (int i = _activeBill.Items.Count - 1; i >= 0; i--)
        {
            if (_activeBill.Items[i].IsBlank && i != _activeBill.Items.Count - 1)
                _activeBill.Items.RemoveAt(i);
        }

        if (_activeBill.Items.Count == 0 || !_activeBill.Items[^1].IsBlank)
        {
            _activeBill.Items.Add(new BillRow { IsBlank = true, Qty = 0 });
        }
    }

    private void AddSampleRow(string code, string item, decimal rate, int qty, decimal disc, decimal gstPct = 0m, decimal availableStock = decimal.MaxValue)
    {
        var row = new BillRow
        {
            IsBlank = false,
            Code = code,
            Item = item,
            Rate = rate,
            Qty = qty,
            DiscPct = disc,
            GstPct = gstPct,
            AvailableStock = availableStock,
            SalesMan = "Nawaz"
        };

        int insertIdx = _activeBill.Items.Count > 0 && _activeBill.Items[^1].IsBlank
            ? _activeBill.Items.Count - 1
            : _activeBill.Items.Count;
        _activeBill.Items.Insert(insertIdx, row);
        EnsureTrailingBlankRow();
        UpdateHeldIndicator();
        CalculateTotals();
    }

    private void CalculateTotals()
    {
        if (TxtGross == null || TxtItemOffer == null || TxtSubTot == null ||
            TxtTax == null || TxtGrandTotal == null || TxtRowCount == null || TxtTotalQty == null)
            return;

        var realItems = GetRealItems(_activeBill).ToList();
        decimal gross = realItems.Sum(r => r.Rate * r.Qty);
        decimal rawTotal = realItems.Sum(r => r.Amount);
        decimal itemOffer = gross - rawTotal;

        // Rate is inclusive of each item's own GST %: back-calculate included GST, do NOT add GST on top
        decimal taxable = 0m;
        decimal tax = 0m;
        foreach (var r in realItems)
        {
            decimal rowAmt = r.Amount;
            decimal rowTaxable = Math.Round(rowAmt / (1m + r.GstPct / 100m), 2);
            taxable += rowTaxable;
            tax += rowAmt - rowTaxable;
        }

        decimal sgst = Math.Round(tax / 2m, 2);
        decimal cgst = tax - sgst;

        if (TxtTaxLabel != null)
        {
            var distinctRates = realItems.Select(r => r.GstPct).Distinct().ToList();
            if (distinctRates.Count == 1)
            {
                decimal half = distinctRates[0] / 2m;
                TxtTaxLabel.Text = $"GST ({distinctRates[0]:0.##}%)";
                if (TxtCgstLabel != null) TxtCgstLabel.Text = $"CGST ({half:0.##}%)";
                if (TxtSgstLabel != null) TxtSgstLabel.Text = $"SGST ({half:0.##}%)";
            }
            else
            {
                TxtTaxLabel.Text = "GST Tax";
                if (TxtCgstLabel != null) TxtCgstLabel.Text = "CGST";
                if (TxtSgstLabel != null) TxtSgstLabel.Text = "SGST";
            }
        }

        // Round total: <= .50 rounds down (e.g. 49.50 -> 49), >= .51 rounds up (e.g. 49.51 -> 50)
        decimal roundedTotal = rawTotal > 0m ? Math.Ceiling(rawTotal - 0.50m) : 0m;
        decimal rounding = roundedTotal - rawTotal;

        TxtGross.Text = gross.ToString("F2");
        TxtItemOffer.Text = itemOffer.ToString("F2");
        TxtSubTot.Text = taxable.ToString("F2");
        if (TxtCgst != null) TxtCgst.Text = cgst.ToString("F2");
        if (TxtSgst != null) TxtSgst.Text = sgst.ToString("F2");
        TxtTax.Text = tax.ToString("F2");
        if (TxtRounding != null)
        {
            TxtRounding.Text = rounding.ToString("+0.00;-0.00;0.00");
        }
        TxtGrandTotal.Text = roundedTotal.ToString("F2");

        TxtRowCount.Text = realItems.Count.ToString();
        TxtTotalQty.Text = realItems.Sum(r => r.Qty).ToString();

        UpdateChange();
    }

    private void UpdateChange()
    {
        if (TxtChangeGiven == null || TxtTendered == null || TxtGrandTotal == null)
            return;

        if (decimal.TryParse(TxtTendered.Text, out decimal tendered) &&
            decimal.TryParse(TxtGrandTotal.Text, out decimal total))
        {
            decimal change = tendered - total;
            TxtChangeGiven.Text = change > 0 ? change.ToString("F2") : "0.00";
        }
    }

    private void TxtTendered_TextChanged(object sender, TextChangedEventArgs e) => UpdateChange();

    // ════════════════════ CUSTOMER LOOKUP & ENTRY ════════════════════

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

    private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(typeof(string)))
        {
            string text = (string)e.DataObject.GetData(typeof(string))!;
            if (string.IsNullOrEmpty(text) || text.Any(c => !char.IsDigit(c)))
                e.CancelCommand();
        }
        else
        {
            e.CancelCommand();
        }
    }

    private void TxtCustomerPhone_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;

        string phone = TxtCustomerPhone.Text.Trim();
        if (string.IsNullOrEmpty(phone))
        {
            // Open Customers List overlay when pressing Enter on empty mobile number
            CustomerOverlay.Show();
            return;
        }

        var existing = DatabaseService.GetCustomerByPhone(phone);
        if (existing.HasValue)
        {
            _activeBill.CustomerPhone = existing.Value.Phone;
            _activeBill.CustomerName = existing.Value.Name;
            TxtCustomerName.Text = existing.Value.Name;
            TxtCustomerStatus.Text = FormatCustomerStatus($"✔ Found: {existing.Value.Name} ({existing.Value.CustCode})", existing.Value.CustCode, existing.Value.Phone, existing.Value.Name);
            SetCustomerLocked(true);
            TxtBarcodeEntry.Focus();
        }
        else
        {
            _activeBill.CustomerPhone = phone;
            _activeBill.CustomerName = string.Empty;
            TxtCustomerName.Clear();
            TxtCustomerStatus.Text = "New customer — enter Name & press Enter";
            TxtCustomerName.Focus();
        }
    }

    private void TxtCustomerName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;

        string phone = TxtCustomerPhone.Text.Trim();
        string name = TxtCustomerName.Text.Trim();
        if (string.IsNullOrEmpty(phone))
        {
            MessageBox.Show("Please enter Customer Mobile number first.", "Customer Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtCustomerPhone.Focus();
            return;
        }
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("Please enter Customer Name.", "Customer Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtCustomerName.Focus();
            return;
        }

        string custCode = DatabaseService.UpsertCustomer(phone, name);
        _activeBill.CustomerPhone = phone;
        _activeBill.CustomerName = name;
        TxtCustomerStatus.Text = $"✔ Saved: {name} ({custCode})";
        SetCustomerLocked(true);
        TxtBarcodeEntry.Focus();
    }

    private bool EnsureCustomerEntered()
    {
        string phone = TxtCustomerPhone.Text.Trim();
        string name = TxtCustomerName.Text.Trim();

        if (string.IsNullOrEmpty(phone))
        {
            MessageBox.Show("Please enter Customer Mobile number before adding items.", "Customer Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtCustomerPhone.Focus();
            return false;
        }

        if (string.IsNullOrEmpty(name))
        {
            var existing = DatabaseService.GetCustomerByPhone(phone);
            if (existing.HasValue)
            {
                name = existing.Value.Name;
                TxtCustomerName.Text = name;
                TxtCustomerStatus.Text = $"✔ Found: {name} ({existing.Value.CustCode})";
            }
            else
            {
                MessageBox.Show("Number not found in database. Please enter Customer Name before adding items.", "Customer Name Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtCustomerStatus.Text = "New customer — enter Name & press Enter";
                TxtCustomerName.Focus();
                return false;
            }
        }
        else if (_activeBill.CustomerPhone != phone || _activeBill.CustomerName != name)
        {
            string custCode = DatabaseService.UpsertCustomer(phone, name);
            TxtCustomerStatus.Text = $"✔ Saved: {name} ({custCode})";
        }

        _activeBill.CustomerPhone = phone;
        _activeBill.CustomerName = name;
        return true;
    }

    private void TxtBarcodeEntry_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Up && GetRealItems(_activeBill).Any())
        {
            e.Handled = true;
            int lastRealIdx = _activeBill.Items.Count >= 2 && _activeBill.Items[^1].IsBlank
                ? _activeBill.Items.Count - 2
                : _activeBill.Items.Count - 1;
            FocusBillCell(_activeBill.Items[Math.Max(0, lastRealIdx)], 0, beginEdit: false);
            return;
        }

        if (e.Key == Key.Down && GetRealItems(_activeBill).Any())
        {
            e.Handled = true;
            FocusBillCell(_activeBill.Items[0], 0, beginEdit: false);
            return;
        }

        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!EnsureCustomerEntered()) return;

        string input = TxtBarcodeEntry.Text.Trim();
        if (!string.IsNullOrEmpty(input))
        {
            var exact = DatabaseService.GetProductByBarcodeOrCode(input);
            if (exact != null)
            {
                OnProductSelectedFromOverlay(exact);
                return;
            }
        }

        ProductOverlay.Show(input);
    }

    private void AddLine_Click(object sender, RoutedEventArgs e)
    {
        OpenProductLookup();
    }

    private void AddSampleItem_Click(object sender, RoutedEventArgs e) =>
        OpenProductLookup();

    private void OpenProductLookup()
    {
        if (!EnsureCustomerEntered()) return;

        string input = TxtBarcodeEntry.Text.Trim();
        ProductOverlay.Show(input);
    }

    private void OnProductSelectedFromOverlay(ProductItem product)
    {
        int alreadyInBill = _activeBill.Items
            .Where(r => r.Code.Equals(product.Code, StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.Qty);

        if (product.Stock <= 0 || alreadyInBill + 1 > product.Stock)
        {
            MessageBox.Show(
                $"Cannot add '{product.Name}'.\nAvailable Stock: {product.Stock:0.##} (Already in bill: {alreadyInBill}).",
                "Insufficient Stock",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            TxtBarcodeEntry.Focus();
            return;
        }

        decimal gstPct = ParseGstPct(product.Gst);
        AddSampleRow(product.Code, product.Name, product.Rate, 1, 0, gstPct, product.Stock);
        TxtBarcodeEntry.Clear();
        HighlightBlankRowCodeCell();
    }

    private void HighlightBlankRowCodeCell()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (ProductOverlay.Visibility == Visibility.Visible ||
                CustomerOverlay.Visibility == Visibility.Visible ||
                BillsOverlay.Visibility == Visibility.Visible ||
                TenderOverlay.Visibility == Visibility.Visible)
                return;

            if (_activeBill.Items.Count > 0)
            {
                var blankRow = _activeBill.Items[^1];
                GridBillItems.ScrollIntoView(blankRow);
                var cell = new DataGridCellInfo(blankRow, GridBillItems.Columns[0]);
                GridBillItems.CurrentCell = cell;
                GridBillItems.SelectedCells.Clear();
                GridBillItems.SelectedCells.Add(cell);
            }
            TxtBarcodeEntry.Focus();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void DeleteBillRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is BillRow row)
        {
            RemoveBillRow(row);
        }
    }

    private void RemoveBillRow(BillRow row)
    {
        if (row.IsBlank) return;

        var confirm = MessageBox.Show(
            $"Remove '{row.Item}' ({row.Code}) from this bill?",
            "Confirm Remove Item",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        int idx = _activeBill.Items.IndexOf(row);
        if (idx < 0) return;

        _activeBill.Items.RemoveAt(idx);
        EnsureTrailingBlankRow();
        UpdateHeldIndicator();
        CalculateTotals();

        if (GetRealItems(_activeBill).Any())
        {
            int nextIdx = Math.Min(idx, _activeBill.Items.Count - 1);
            FocusBillCell(_activeBill.Items[nextIdx], 0);
        }
        else
        {
            TxtBarcodeEntry.Focus();
        }
    }

    private void GridBillItems_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        if (e.Row.Item is BillRow row)
        {
            int colIdx = GridBillItems.Columns.IndexOf(e.Column);
            if (row.IsBlank && colIdx != 0)
                e.Cancel = true;
            else if (!row.IsBlank && colIdx == 0)
                e.Cancel = true;
        }
    }

    private void FocusBillCell(BillRow row, int colIdx, bool beginEdit = false)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (ProductOverlay.Visibility == Visibility.Visible ||
                CustomerOverlay.Visibility == Visibility.Visible ||
                BillsOverlay.Visibility == Visibility.Visible ||
                TenderOverlay.Visibility == Visibility.Visible)
                return;

            GridBillItems.Focus();
            GridBillItems.ScrollIntoView(row);
            GridBillItems.CurrentCell = new DataGridCellInfo(row, GridBillItems.Columns[colIdx]);
            GridBillItems.SelectedCells.Clear();
            GridBillItems.SelectedCells.Add(GridBillItems.CurrentCell);
            if (beginEdit && (colIdx == 3 || colIdx == 4))
            {
                GridBillItems.BeginEdit();
                Dispatcher.InvokeAsync(() =>
                {
                    if (Keyboard.FocusedElement is TextBox tb)
                        tb.SelectAll();
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void GridBillItems_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var current = GridBillItems.CurrentCell;
        if (current.Item is not BillRow row || current.Column == null) return;

        int rowIdx = _activeBill.Items.IndexOf(row);
        int colIdx = GridBillItems.Columns.IndexOf(current.Column);

        if (e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox)
        {
            if (!row.IsBlank)
            {
                e.Handled = true;
                RemoveBillRow(row);
            }
            return;
        }

        if (e.Key == Key.Escape && Keyboard.FocusedElement is not TextBox)
        {
            e.Handled = true;
            HighlightBlankRowCodeCell();
            return;
        }

        int[] allowedCols = [0, 3, 4]; // Code(0), Qty(3), Dis%(4)

        if (e.Key == Key.Up || e.Key == Key.Down)
        {
            int targetRowIdx = e.Key == Key.Up ? rowIdx - 1 : rowIdx + 1;
            if (targetRowIdx >= 0 && targetRowIdx < _activeBill.Items.Count)
            {
                e.Handled = true;
                GridBillItems.CommitEdit(DataGridEditingUnit.Cell, true);
                GridBillItems.CommitEdit(DataGridEditingUnit.Row, true);
                CalculateTotals();
                var targetRow = _activeBill.Items[targetRowIdx];
                if (targetRow.IsBlank)
                {
                    HighlightBlankRowCodeCell();
                }
                else
                {
                    int targetCol = allowedCols.Contains(colIdx) ? colIdx : 3;
                    FocusBillCell(targetRow, targetCol, beginEdit: false);
                }
            }
            else if (e.Key == Key.Down && row.IsBlank)
            {
                e.Handled = true;
                HighlightBlankRowCodeCell();
            }
            return;
        }

        if (e.Key == Key.Left || e.Key == Key.Right)
        {
            if (row.IsBlank) return;
            int pos = Array.IndexOf(allowedCols, colIdx);
            int nextPos = e.Key == Key.Left ? Math.Max(0, pos - 1) : Math.Min(allowedCols.Length - 1, pos + 1);
            if (pos >= 0 && nextPos != pos)
            {
                e.Handled = true;
                GridBillItems.CommitEdit(DataGridEditingUnit.Cell, true);
                GridBillItems.CommitEdit(DataGridEditingUnit.Row, true);
                CalculateTotals();
                int targetCol = allowedCols[nextPos];
                FocusBillCell(row, targetCol, beginEdit: false);
            }
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            string? editedText = (Keyboard.FocusedElement as TextBox)?.Text;
            GridBillItems.CommitEdit(DataGridEditingUnit.Cell, true);
            GridBillItems.CommitEdit(DataGridEditingUnit.Row, true);
            CalculateTotals();

            if (row.IsBlank && colIdx == 0)
            {
                row.Code = string.Empty;
                if (!EnsureCustomerEntered()) return;

                string query = (editedText ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(query))
                {
                    var exact = DatabaseService.GetProductByBarcodeOrCode(query);
                    if (exact != null)
                    {
                        OnProductSelectedFromOverlay(exact);
                        return;
                    }
                }
                ProductOverlay.Show(query);
                return;
            }

            if (colIdx == 0)
            {
                FocusBillCell(row, 3, beginEdit: false);
            }
            else if (colIdx == 3)
            {
                FocusBillCell(row, 4, beginEdit: false);
            }
            else if (rowIdx + 1 < _activeBill.Items.Count)
            {
                var nextRow = _activeBill.Items[rowIdx + 1];
                if (nextRow.IsBlank)
                    HighlightBlankRowCodeCell();
                else
                    FocusBillCell(nextRow, 3, beginEdit: false);
            }
            else
            {
                HighlightBlankRowCodeCell();
            }
        }
    }

    private void GridBillItems_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (e.Row.Item is BillRow row)
            {
                if (row.Qty < 1) row.Qty = 1;

                int otherQty = _activeBill.Items
                    .Where(r => r != row && r.Code.Equals(row.Code, StringComparison.OrdinalIgnoreCase))
                    .Sum(r => r.Qty);

                int maxAllowed = row.AvailableStock == decimal.MaxValue
                    ? int.MaxValue
                    : Math.Max(0, (int)Math.Floor(row.AvailableStock) - otherQty);

                if (row.Qty > maxAllowed)
                {
                    row.Qty = Math.Max(1, maxAllowed);
                    MessageBox.Show(
                        $"Cannot exceed available stock ({row.AvailableStock:0.##}) for '{row.Item}'.",
                        "Stock Limit",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    GridBillItems.Items.Refresh();
                }
            }
            CalculateTotals();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SaveAndPrint_Click(object sender, RoutedEventArgs e)
    {
        if (!GetRealItems(_activeBill).Any())
        {
            MessageBox.Show("Cannot save an empty bill. Please add items first.", "QuickPOS", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        decimal.TryParse(TxtGrandTotal.Text, out decimal total);
        string currentTendered = TxtTendered?.Text ?? total.ToString("F2");

        string phone = !string.IsNullOrWhiteSpace(_activeBill.CustomerPhone) ? _activeBill.CustomerPhone : TxtCustomerPhone.Text.Trim();
        string name = !string.IsNullOrWhiteSpace(_activeBill.CustomerName) ? _activeBill.CustomerName : TxtCustomerName.Text.Trim();
        string custCode = !string.IsNullOrWhiteSpace(phone) ? (DatabaseService.GetCustomerByPhone(phone)?.CustCode ?? string.Empty) : string.Empty;
        decimal availCredit = DatabaseService.GetAvailableCreditTotal(custCode, phone, name);

        // Open Payment Tender Modal Overlay in the center of the screen
        TenderOverlay.Show(_activeBill.BillNo, total, GetRealItems(_activeBill).Count(), currentTendered, returnMode: false, advanceCredit: availCredit);
    }

    private void OnPaymentConfirmed(PaymentResult payment)
    {
        decimal.TryParse(TxtSubTot.Text, out decimal subTotal);
        decimal.TryParse(TxtTax.Text, out decimal tax);
        decimal total = payment.AmountDue;
        string tendered = payment.Tendered.ToString("F2");
        string change = payment.Change.ToString("F2");

        if (TxtTendered != null) TxtTendered.Text = tendered;
        if (TxtChangeGiven != null) TxtChangeGiven.Text = change;
        _activeBill.TenderedText = tendered;

        var realItems = GetRealItems(_activeBill).ToList();
        var lineItems = realItems.Select(r => (r.Code, r.Item, r.Qty, r.Rate, r.Amount));

        string customerName = !string.IsNullOrWhiteSpace(_activeBill.CustomerName)
            ? _activeBill.CustomerName
            : TxtCustomerName.Text.Trim();
        if (string.IsNullOrWhiteSpace(customerName)) customerName = "Walk-in Customer";

        // Deduct sold quantities from SQLite product stock
        foreach (var item in realItems)
        {
            DatabaseService.DeductStock(item.Code, item.Qty);
        }

        // Send to physical default printer if printing requested
        string defaultPrinter = ThermalPrinterService.GetDefaultPrinterName();

        // Save bill in SQLite & generate tender-prefixed Bill No (CA1, CC1, WL1...)
        var savedItems = realItems.Select(r => new SavedBillItem
        {
            Code = r.Code,
            Item = r.Item,
            Rate = r.Rate,
            Qty = r.Qty,
            DiscPct = r.DiscPct
        });
        string custCode = !string.IsNullOrWhiteSpace(_activeBill.CustomerPhone)
            ? (DatabaseService.GetCustomerByPhone(_activeBill.CustomerPhone)?.CustCode ?? "1")
            : "1";
        bool willPrint = payment.ShouldPrint && !string.IsNullOrEmpty(defaultPrinter);
        string finalBillNo = BillsOverlay.AddBillRecord(_activeBill.BillNo, total, customerName, willPrint, payment.TenderType, savedItems, payment.Rrn, custCode);

        if (payment.AdvanceApplied > 0m)
        {
            DatabaseService.ApplyCreditNotes(custCode, _activeBill.CustomerPhone, customerName, payment.AdvanceApplied, finalBillNo);
        }

        // Build actual ESC/POS binary data and receipt text with the final bill number
        var (escPosBytes, receiptText) = ThermalPrinterService.BuildReceipt(
            "WHITE TAG",
            finalBillNo,
            lineItems,
            subTotal,
            tax,
            total,
            tendered,
            change,
            payment.TenderType,
            payment.Rrn,
            customerName);

        // Save a digital copy in Documents\QuickPOS_Receipts
        string receiptFile = string.Empty;
        try
        {
            string receiptsDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "QuickPOS_Receipts");
            System.IO.Directory.CreateDirectory(receiptsDir);
            string safeBillNo = finalBillNo.Replace("#", "").Replace("-", "_");
            receiptFile = System.IO.Path.Combine(receiptsDir, $"Receipt_{safeBillNo}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            System.IO.File.WriteAllText(receiptFile, receiptText);
        }
        catch { }

        bool printed = false;
        if (willPrint)
        {
            printed = ThermalPrinterService.PrintRawToPrinter(defaultPrinter, escPosBytes);
        }

        string rrnMsg = string.IsNullOrWhiteSpace(payment.Rrn) ? "" : $"\nRRN / Ref: {payment.Rrn}";

        if (payment.ShouldPrint)
        {
            if (printed)
            {
                MessageBox.Show(
                    $"Bill {finalBillNo} Saved!\nPayment: {payment.TenderType} (Rs. {total:F2}){rrnMsg}\nReceipt printed on: {defaultPrinter}!",
                    "Bill Saved & Receipt Printed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(
                    $"Bill {finalBillNo} Saved!\nPayment: {payment.TenderType} (Rs. {total:F2}){rrnMsg}\nReceipt saved to:\n{receiptFile}",
                    "Bill Saved",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        else
        {
            MessageBox.Show(
                $"Bill {finalBillNo} Saved successfully [No Print]!\nPayment: {payment.TenderType} (Rs. {total:F2}){rrnMsg}\nReceipt copy saved to:\n{receiptFile}",
                "Bill Saved [No Print]",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        // Close finished bill
        CloseBillSession(_activeBill);
    }

    private void ViewBills_Click(object sender, RoutedEventArgs e)
    {
        BillsOverlay.Show();
    }

    private void SalesReturn_Click(object sender, RoutedEventArgs e)
    {
        ReturnRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ClearBill_Click(object sender, RoutedEventArgs e)
    {
        if (GetRealItems(_activeBill).Any())
        {
            var result = MessageBox.Show(
                "Are you sure you want to clear all items from this bill?",
                "Clear Bill",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;
        }

        ResetActiveBill(clearCustomer: false);
    }

    private void ResetActiveBill(bool clearCustomer = true)
    {
        _activeBill.Items.Clear();
        EnsureTrailingBlankRow();
        if (clearCustomer)
        {
            _activeBill.Id = DatabaseService.GetNextSalesBillNumber();
            if (TxtBillNo != null) TxtBillNo.Text = _activeBill.BillNo;
            _activeBill.CustomerPhone = string.Empty;
            _activeBill.CustomerName = string.Empty;
            if (TxtCustomerPhone != null) TxtCustomerPhone.Clear();
            if (TxtCustomerName != null) TxtCustomerName.Clear();
            if (TxtCustomerStatus != null) TxtCustomerStatus.Text = "Enter customer mobile & press Enter";
            SetCustomerLocked(false);
        }
        if (TxtTendered != null) TxtTendered.Text = "0.00";
        if (TxtChangeGiven != null) TxtChangeGiven.Text = "0.00";
        UpdateHeldIndicator();
        EnsureTrailingBlankRow();
        CalculateTotals();

        if (clearCustomer)
            TxtCustomerPhone?.Focus();
        else
            TxtBarcodeEntry?.Focus();
    }

    private void CloseBill_Click(object sender, RoutedEventArgs e)
    {
        int realCount = GetRealItems(_activeBill).Count();
        if (_openBills.Count > 1)
        {
            // If the bill being closed has items, confirm with user
            if (realCount > 0)
            {
                var result = MessageBox.Show(
                    $"Close Bill {_activeBill.BillNo} with {realCount} item(s)?\nThe other open bill will remain intact.",
                    "Close Current Bill",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result != MessageBoxResult.Yes) return;
            }

            // Close ONLY this bill session, and stay on the remaining bill!
            CloseBillSession(_activeBill);
        }
        else
        {
            // Only 1 bill remaining: clear all (items + customer) without saving, then close to Dashboard
            if (realCount > 0)
            {
                var result = MessageBox.Show(
                    "This bill has items added. Are you sure you want to close Sales Bill without saving?",
                    "Close Sales Bill",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result != MessageBoxResult.Yes) return;
            }

            ResetActiveBill(clearCustomer: true);
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SelectCustomer_Click(object sender, RoutedEventArgs e)
    {
        if (IsCustomerLocked)
        {
            TxtBarcodeEntry.Focus();
            return;
        }
        CustomerOverlay.Show();
    }

    private static string FormatCustomerStatus(string baseStatus, string custCode, string phone, string name)
    {
        decimal availCredit = DatabaseService.GetAvailableCreditTotal(custCode, phone, name);
        return availCredit > 0m ? $"{baseStatus}  •  Credit: Rs. {availCredit:F2}" : baseStatus;
    }

    private void OnCustomerSelectedFromOverlay(CustomerRecord cust)
    {
        _activeBill.CustomerPhone = cust.Phone;
        _activeBill.CustomerName = cust.Name;
        TxtCustomerPhone.Text = cust.Phone;
        TxtCustomerName.Text = cust.Name;
        TxtCustomerStatus.Text = FormatCustomerStatus($"✔ Imported: {cust.Name} ({cust.CustCode})", cust.CustCode, cust.Phone, cust.Name);
        SetCustomerLocked(true);
        TxtBarcodeEntry.Focus();
    }

    private void FKey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            MessageBox.Show($"Executed command: {btn.Tag}", "Function Key", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
