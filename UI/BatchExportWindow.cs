using System.IO;
using MessageBox = System.Windows.MessageBox;
using Autodesk.Revit.DB;
using FILIN.BatchExport.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WpfBinding = System.Windows.Data.Binding;

namespace FILIN.BatchExport.UI;

public sealed class BatchExportWindow : Window
{
    private readonly ObservableCollection<SheetItem> _sheets;
    private readonly ICollectionView _sheetView;
    private readonly ProfileStore _profileStore;
    private List<PdfColorProfile> _profiles;
    private readonly TextBox _search = new() { Width = 280, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBox _folder = new() { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly CheckBox _pdf = new() { Content = "PDF", IsChecked = true, FontSize = 14, Margin = new Thickness(0, 0, 18, 0) };
    private readonly CheckBox _dwg = new() { Content = "DWG", IsChecked = true, FontSize = 14 };
    private readonly CheckBox _applyProfile = new() { Content = "Применить профиль преобразования цветов", IsChecked = true, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ComboBox _profilePicker = new() { Width = 300, DisplayMemberPath = nameof(PdfColorProfile.Name) };
    private readonly DataGrid _grid = new();

    public bool ExportPdf => _pdf.IsChecked == true;
    public bool ExportDwg => _dwg.IsChecked == true;
    public bool ApplyColorProfile => ExportPdf && _applyProfile.IsChecked == true;
    public PdfColorProfile SelectedProfile => (_profilePicker.SelectedItem as PdfColorProfile)?.Clone()
        ?? new PdfColorProfile { Enabled = false };
    public string OutputFolder => _folder.Text.Trim();
    public List<SheetItem> SelectedSheets => _sheets.Where(x => x.IsSelected).ToList();

    public BatchExportWindow(List<SheetItem> sheets, string defaultFolder, ProfileStore profileStore)
    {
        _sheets = new ObservableCollection<SheetItem>(sheets);
        _sheetView = CollectionViewSource.GetDefaultView(_sheets);
        _profileStore = profileStore;
        _profiles = profileStore.Load();

        Title = "FILIN Batch Export";
        Width = 1080;
        Height = 740;
        MinWidth = 900;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = System.Windows.Media.Brushes.White;

        var root = new DockPanel { Margin = new Thickness(18) };
        Content = root;

        var footer = BuildFooter();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        heading.Children.Add(new TextBlock { Text = "FILIN Batch Export", FontSize = 25, FontWeight = FontWeights.Bold });
        heading.Children.Add(new TextBlock
        {
            Text = "Пакетный экспорт листов. Формат PDF определяется по размеру листа.",
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 3, 0, 0)
        });

        var searchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        searchRow.Children.Add(_search);
        var selectAll = new Button { Content = "Выбрать все", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
        selectAll.Click += (_, _) => { foreach (SheetItem item in _sheets) item.IsSelected = true; };
        var selectNone = new Button { Content = "Снять выделение", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0) };
        selectNone.Click += (_, _) => { foreach (SheetItem item in _sheets) item.IsSelected = false; };
        searchRow.Children.Add(selectAll);
        searchRow.Children.Add(selectNone);
        heading.Children.Add(searchRow);

        _search.TextChanged += (_, _) =>
        {
            string query = _search.Text.Trim();
            _sheetView.Filter = obj => obj is SheetItem item &&
                (string.IsNullOrEmpty(query) ||
                 item.Number.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 item.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
            _sheetView.Refresh();
        };

        ConfigureGrid();
        root.Children.Add(_grid);

        var bottomSettings = BuildSettings(defaultFolder);
        DockPanel.SetDock(bottomSettings, Dock.Bottom);
        root.Children.Add(bottomSettings);

        _profilePicker.ItemsSource = _profiles;
        if (_profiles.Count > 0) _profilePicker.SelectedIndex = 0;
    }

    private UIElement BuildFooter()
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = "Отмена", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => DialogResult = false;
        var export = new Button
        {
            Content = "Экспорт",
            Padding = new Thickness(26, 8, 26, 8),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(208, 3, 78)),
            Foreground = System.Windows.Media.Brushes.White,
            FontWeight = FontWeights.Bold,
            IsDefault = true
        };
        export.Click += (_, _) =>
        {
            if (!ExportPdf && !ExportDwg)
            {
                MessageBox.Show(this, "Выберите формат экспорта.", "FILIN", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (SelectedSheets.Count == 0)
            {
                MessageBox.Show(this, "Выберите хотя бы один лист.", "FILIN", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(OutputFolder))
            {
                MessageBox.Show(this, "Укажите папку экспорта.", "FILIN", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(export);
        return buttons;
    }

    private UIElement BuildSettings(string defaultFolder)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var formatRow = new StackPanel { Orientation = Orientation.Horizontal };
        formatRow.Children.Add(_pdf);
        formatRow.Children.Add(_dwg);
        panel.Children.Add(formatRow);

        var profileRow = new WrapPanel { Margin = new Thickness(0, 7, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        profileRow.Children.Add(new TextBlock { Text = "Цветовой профиль PDF:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        profileRow.Children.Add(_profilePicker);
        var editProfiles = new Button { Content = "Профили…", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
        editProfiles.Click += (_, _) =>
        {
            var editorProfiles = _profileStore.Load();
            var editor = new ProfileEditorWindow(_profileStore, editorProfiles) { Owner = this };
            editor.ShowDialog();
            _profiles = _profileStore.Load();
            _profilePicker.ItemsSource = null;
            _profilePicker.ItemsSource = _profiles;
            if (_profiles.Count > 0) _profilePicker.SelectedIndex = 0;
        };
        profileRow.Children.Add(editProfiles);
        panel.Children.Add(profileRow);
        panel.Children.Add(_applyProfile);
        _applyProfile.IsEnabled = ExportPdf;
        _pdf.Checked += (_, _) => _applyProfile.IsEnabled = true;
        _pdf.Unchecked += (_, _) => _applyProfile.IsEnabled = false;

        var folderRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var browse = new Button { Content = "Обзор…", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Выберите папку экспорта",
                InitialDirectory = Directory.Exists(_folder.Text)
                    ? _folder.Text
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Multiselect = false
            };

            if (dialog.ShowDialog(this) == true)
                _folder.Text = dialog.FolderName;
        };
        DockPanel.SetDock(browse, Dock.Right);
        folderRow.Children.Add(browse);
        _folder.Text = defaultFolder;
        folderRow.Children.Add(_folder);
        panel.Children.Add(folderRow);
        return panel;
    }

    private void ConfigureGrid()
    {
        _grid.AutoGenerateColumns = false;
        _grid.CanUserAddRows = false;
        _grid.CanUserDeleteRows = false;
        _grid.IsReadOnly = false;
        _grid.SelectionUnit = DataGridSelectionUnit.FullRow;
        _grid.GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;
        _grid.ItemsSource = _sheetView;
        _grid.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = "Выбор",
            Binding = new WpfBinding(nameof(SheetItem.IsSelected)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = 58
        });
        _grid.Columns.Add(new DataGridTextColumn { Header = "Номер", Binding = new WpfBinding(nameof(SheetItem.Number)), Width = 110, IsReadOnly = true });
        _grid.Columns.Add(new DataGridTextColumn { Header = "Название", Binding = new WpfBinding(nameof(SheetItem.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
        _grid.Columns.Add(new DataGridTextColumn { Header = "Размер штампа / листа", Binding = new WpfBinding(nameof(SheetItem.SizeText)), Width = 170, IsReadOnly = true });
        _grid.Columns.Add(new DataGridTextColumn { Header = "Формат PDF", Binding = new WpfBinding(nameof(SheetItem.PdfPaperFormatText)), Width = 190, IsReadOnly = true });
        _grid.Columns.Add(new DataGridTextColumn { Header = "Семейство штампа", Binding = new WpfBinding(nameof(SheetItem.TitleBlockName)), Width = 190, IsReadOnly = true });
    }
}
