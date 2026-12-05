using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickPos.Components;

public class ProductItem
{
    public int Sno { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Alias { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string HsnCode { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Style { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public decimal Rate { get; set; }
    public string Gst { get; set; } = "12%";
}

public sealed class LookupDisplayRow
{
    public int Sno { get; set; }
    public string Title { get; set; } = string.Empty;
    public string SubInfo { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string HsnCode { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public decimal Rate { get; set; }
    public string Gst { get; set; } = string.Empty;
    public ProductItem? LeafProduct { get; set; }
    public List<ProductItem> GroupProducts { get; set; } = [];
}

public partial class ProductLookupOverlay : UserControl
{
    private enum LookupStage { Items, Styles, Sizes }

    private readonly List<ProductItem> _allProducts = [];
    private List<LookupDisplayRow> _currentRows = [];
    private List<LookupDisplayRow> _filteredRows = [];

    private LookupStage _stage = LookupStage.Items;
    private string _selectedBaseName = string.Empty;
    private string _selectedStyle = string.Empty;
    private List<ProductItem> _selectedItemGroup = [];
    private List<ProductItem> _selectedStyleGroup = [];
    private bool _skippedStyles;

    public bool UseItemMaster { get; set; }

    public event Action<ProductItem>? ProductSelected;
    public event Action? CloseRequested;

    public ProductLookupOverlay()
    {
        InitializeComponent();
        LoadCatalogFromDb();
        ShowItemsStage();
    }

    private void LoadCatalogFromDb()
    {
        _allProducts.Clear();
        _allProducts.AddRange(UseItemMaster
            ? Services.DatabaseService.GetItemMaster()
            : Services.DatabaseService.GetProducts());
    }

    public void Show(string initialSearch = "")
    {
        LoadCatalogFromDb();
        Visibility = Visibility.Visible;
        ShowItemsStage(initialSearch);
        Dispatcher.InvokeAsync(() =>
        {
            TxtSearch.Focus();
            TxtSearch.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
    }

    private static string GetBaseName(ProductItem p)
    {
        string name = p.Name.Trim();
        if (!string.IsNullOrWhiteSpace(p.Size))
        {
            string sizeSuffix = $" ({p.Size.Trim()})";
            if (name.EndsWith(sizeSuffix, StringComparison.OrdinalIgnoreCase))
                name = name[..^sizeSuffix.Length].Trim();
        }
        if (!string.IsNullOrWhiteSpace(p.Style))
        {
            string styleSuffix = $" - {p.Style.Trim()}";
            if (name.EndsWith(styleSuffix, StringComparison.OrdinalIgnoreCase))
                name = name[..^styleSuffix.Length].Trim();
        }
        return name;
    }

    private void ShowItemsStage(string initialSearch = "")
    {
        _stage = LookupStage.Items;
        _selectedBaseName = string.Empty;
        _selectedStyle = string.Empty;
        _selectedItemGroup = [];
        _selectedStyleGroup = [];
        _skippedStyles = false;

        BtnBack.Visibility = Visibility.Collapsed;
        TxtHeaderTitle.Text = "Products List";
        ColTitle.Header = "Item Name";
        ColSubInfo.Header = "Brand / Variants";
        BtnSelect.Content = "Select (Enter)";

        _currentRows = _allProducts
            .GroupBy(GetBaseName, StringComparer.OrdinalIgnoreCase)
            .Select((grp, idx) =>
            {
                var items = grp.ToList();
                var first = items[0];
                string brand = items.Select(x => x.Brand).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b)) ?? string.Empty;
                string sub = items.Count == 1
                    ? (string.IsNullOrEmpty(brand) ? first.Barcode : brand)
                    : (string.IsNullOrEmpty(brand) ? $"{items.Count} variants" : $"{brand} ({items.Count})");

                return new LookupDisplayRow
                {
                    Sno = idx + 1,
                    Title = grp.Key,
                    SubInfo = sub,
                    Code = items.Count == 1 ? first.Code : "Group",
                    HsnCode = first.HsnCode,
                    Stock = items.Sum(x => x.Stock),
                    Rate = first.Rate,
                    Gst = first.Gst,
                    LeafProduct = items.Count == 1 ? first : null,
                    GroupProducts = items
                };
            })
            .ToList();

        TxtSearch.Text = initialSearch;
        TxtSearch.SelectAll();
        ApplyFilter(initialSearch);
    }

    private void ShowStylesStage(string baseName, List<ProductItem> group)
    {
        _stage = LookupStage.Styles;
        _selectedBaseName = baseName;
        _selectedItemGroup = group;
        _skippedStyles = false;

        BtnBack.Visibility = Visibility.Visible;
        TxtHeaderTitle.Text = $"{baseName}  ›  Select Style";
        ColTitle.Header = "Style";
        ColSubInfo.Header = "Sizes";
        BtnSelect.Content = "Open Style (Enter)";

        _currentRows = group
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Style) ? "(Default)" : p.Style.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select((grp, idx) =>
            {
                var items = grp.ToList();
                var first = items[0];
                var sizes = string.Join(", ", items.Select(x => x.Size).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
                return new LookupDisplayRow
                {
                    Sno = idx + 1,
                    Title = grp.Key,
                    SubInfo = string.IsNullOrEmpty(sizes) ? $"{items.Count} item(s)" : sizes,
                    Code = items.Count == 1 ? first.Code : $"{items.Count} sizes",
                    HsnCode = first.HsnCode,
                    Stock = items.Sum(x => x.Stock),
                    Rate = first.Rate,
                    Gst = first.Gst,
                    LeafProduct = items.Count == 1 ? first : null,
                    GroupProducts = items
                };
            })
            .ToList();

        TxtSearch.Text = string.Empty;
        ApplyFilter(string.Empty);
        TxtSearch.Focus();
    }

    private void ShowSizesStage(string baseName, string styleLabel, List<ProductItem> group, bool skippedStyles)
    {
        _stage = LookupStage.Sizes;
        _selectedBaseName = baseName;
        _selectedStyle = styleLabel;
        _selectedStyleGroup = group;
        _skippedStyles = skippedStyles;

        BtnBack.Visibility = Visibility.Visible;
        TxtHeaderTitle.Text = string.IsNullOrEmpty(styleLabel) || styleLabel == "(Default)"
            ? $"{baseName}  ›  Select Size"
            : $"{baseName}  ›  Style: {styleLabel}  ›  Select Size";
        ColTitle.Header = "Size";
        ColSubInfo.Header = "Barcode";
        BtnSelect.Content = "Add Item (Enter)";

        _currentRows = group.Select((p, idx) => new LookupDisplayRow
        {
            Sno = idx + 1,
            Title = string.IsNullOrWhiteSpace(p.Size) ? p.Name : p.Size,
            SubInfo = p.Barcode,
            Code = p.Code,
            HsnCode = p.HsnCode,
            Stock = p.Stock,
            Rate = p.Rate,
            Gst = p.Gst,
            LeafProduct = p,
            GroupProducts = [p]
        }).ToList();

        TxtSearch.Text = string.Empty;
        ApplyFilter(string.Empty);
        TxtSearch.Focus();
    }

    private void ApplyFilter(string query)
    {
        string q = query.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(q))
        {
            _filteredRows = [.. _currentRows];
        }
        else
        {
            _filteredRows = _currentRows.Where(r =>
                r.Title.ToLowerInvariant().Contains(q) ||
                r.SubInfo.ToLowerInvariant().Contains(q) ||
                r.Code.ToLowerInvariant().Contains(q) ||
                r.HsnCode.ToLowerInvariant().Contains(q) ||
                r.GroupProducts.Any(p =>
                    p.Barcode.ToLowerInvariant().Contains(q) ||
                    p.Code.ToLowerInvariant().Contains(q) ||
                    p.Style.ToLowerInvariant().Contains(q) ||
                    p.Size.ToLowerInvariant().Contains(q) ||
                    p.Brand.ToLowerInvariant().Contains(q))
            ).ToList();
        }

        GridProducts.ItemsSource = _filteredRows;
        if (_filteredRows.Count > 0)
        {
            GridProducts.SelectedIndex = 0;
            GridProducts.ScrollIntoView(_filteredRows[0]);
        }
        UpdateRecordsCount();
    }

    private void UpdateRecordsCount()
    {
        int sel = GridProducts.SelectedIndex >= 0 ? GridProducts.SelectedIndex + 1 : (_filteredRows.Count > 0 ? 1 : 0);
        TxtRecordsCount.Text = $"Records : {sel}/{_filteredRows.Count}";
    }

    private void ConfirmSelection()
    {
        var selected = GridProducts.SelectedItem as LookupDisplayRow
            ?? (_filteredRows.Count > 0 ? _filteredRows[0] : null);
        if (selected == null) return;

        if (_stage == LookupStage.Items)
        {
            if (selected.GroupProducts.Count == 1)
            {
                Hide();
                ProductSelected?.Invoke(selected.GroupProducts[0]);
                return;
            }

            var distinctStyles = selected.GroupProducts
                .Select(p => p.Style.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (distinctStyles.Count >= 1)
                ShowStylesStage(selected.Title, selected.GroupProducts);
            else
                ShowSizesStage(selected.Title, string.Empty, selected.GroupProducts, skippedStyles: true);
        }
        else if (_stage == LookupStage.Styles)
        {
            if (selected.GroupProducts.Count == 1)
            {
                Hide();
                ProductSelected?.Invoke(selected.GroupProducts[0]);
            }
            else
            {
                ShowSizesStage(_selectedBaseName, selected.Title, selected.GroupProducts, skippedStyles: false);
            }
        }
        else if (_stage == LookupStage.Sizes && selected.LeafProduct != null)
        {
            Hide();
            ProductSelected?.Invoke(selected.LeafProduct);
        }
    }

    private void BackOrClose()
    {
        if (_stage == LookupStage.Sizes && !_skippedStyles)
        {
            ShowStylesStage(_selectedBaseName, _selectedItemGroup);
        }
        else if (_stage == LookupStage.Sizes || _stage == LookupStage.Styles)
        {
            ShowItemsStage();
            TxtSearch.Focus();
        }
        else
        {
            Hide();
            CloseRequested?.Invoke();
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => BackOrClose();

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter(TxtSearch.Text);

    private void TxtSearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            e.Handled = true;
            if (GridProducts.SelectedIndex < _filteredRows.Count - 1)
            {
                GridProducts.SelectedIndex++;
                GridProducts.ScrollIntoView(GridProducts.SelectedItem);
                UpdateRecordsCount();
            }
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            if (GridProducts.SelectedIndex > 0)
            {
                GridProducts.SelectedIndex--;
                GridProducts.ScrollIntoView(GridProducts.SelectedItem);
                UpdateRecordsCount();
            }
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConfirmSelection();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            BackOrClose();
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConfirmSelection();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            BackOrClose();
        }
    }

    private void GridProducts_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConfirmSelection();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            BackOrClose();
        }
    }

    private void GridProducts_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateRecordsCount();
    private void GridProducts_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ConfirmSelection();
    private void SelectProduct_Click(object sender, RoutedEventArgs e) => ConfirmSelection();

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        CloseRequested?.Invoke();
    }
}
