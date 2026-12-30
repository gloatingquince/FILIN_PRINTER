using MessageBox = System.Windows.MessageBox;
using FILIN.BatchExport.Models;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace FILIN.BatchExport.UI;

public sealed class ProfileEditorWindow : Window
{
    private readonly ProfileStore _store;
    private readonly List<PdfColorProfile> _profiles;
    private readonly ComboBox _profilePicker = new() { MinWidth = 250, DisplayMemberPath = nameof(PdfColorProfile.Name) };
    private readonly TextBox _profileName = new() { MinWidth = 250, Height = 28, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly DataGrid _grid = new()
    {
        AutoGenerateColumns = false,
        CanUserAddRows = false,
        CanUserDeleteRows = false,
        IsReadOnly = false,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
    };
    private ObservableCollection<RgbColor> _colors = new();
    private PdfColorProfile? _current;

    public ProfileEditorWindow(ProfileStore store, List<PdfColorProfile> profiles)
    {
        _store = store;
        _profiles = profiles;
        Title = "FILIN · Профили цветов PDF";
        Width = 720;
        Height = 500;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var save = new Button { Content = "Сохранить профили", Padding = new Thickness(16, 7, 16, 7), IsDefault = true };
        save.Click += Save_Click;
        var close = new Button { Content = "Закрыть", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0) };
        close.Click += (_, _) => Close();
        footer.Children.Add(save);
        footer.Children.Add(close);

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        top.Children.Add(new TextBlock { Text = "Профиль", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
        var profileRow = new StackPanel { Orientation = Orientation.Horizontal };
        profileRow.Children.Add(_profilePicker);
        var newProfile = new Button { Content = "Новый профиль", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 4, 12, 4) };
        newProfile.Click += NewProfile_Click;
        profileRow.Children.Add(newProfile);
        top.Children.Add(profileRow);

        top.Children.Add(new TextBlock { Text = "Название профиля", Margin = new Thickness(0, 12, 0, 4) });
        top.Children.Add(_profileName);

        _grid.Columns.Add(new DataGridTextColumn { Header = "Название", Binding = new Binding(nameof(RgbColor.Name)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.Columns.Add(new DataGridTextColumn { Header = "R", Binding = new Binding(nameof(RgbColor.R)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 70 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "G", Binding = new Binding(nameof(RgbColor.G)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 70 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "B", Binding = new Binding(nameof(RgbColor.B)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 70 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "HEX", Binding = new Binding(nameof(RgbColor.Hex)), IsReadOnly = true, Width = 110 });
        root.Children.Add(_grid);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        root.Children.Add(actions);
        var addColor = new Button { Content = "Добавить RGB", Padding = new Thickness(12, 5, 12, 5) };
        addColor.Click += AddColor_Click;
        var removeColor = new Button { Content = "Удалить выбранный", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 5, 12, 5) };
        removeColor.Click += RemoveColor_Click;
        actions.Children.Add(addColor);
        actions.Children.Add(removeColor);

        _profilePicker.ItemsSource = _profiles;
        _profilePicker.SelectionChanged += ProfilePicker_SelectionChanged;
        _profilePicker.SelectedIndex = _profiles.Count > 0 ? 0 : -1;
    }

    private void ProfilePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        CommitCurrent();
        _current = _profilePicker.SelectedItem as PdfColorProfile;
        _profileName.Text = _current?.Name ?? "";
        _colors = new ObservableCollection<RgbColor>(_current?.Exceptions.Select(CloneColor) ?? Enumerable.Empty<RgbColor>());
        _grid.ItemsSource = _colors;
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        CommitCurrent();
        var profile = new PdfColorProfile { Name = "Новый профиль", Enabled = true };
        _profiles.Add(profile);
        _profilePicker.ItemsSource = null;
        _profilePicker.ItemsSource = _profiles;
        _profilePicker.SelectedItem = profile;
    }

    private void AddColor_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new RgbColorDialog { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result != null)
            _colors.Add(dialog.Result);
    }

    private void RemoveColor_Click(object sender, RoutedEventArgs e)
    {
        if (_grid.SelectedItem is RgbColor color)
            _colors.Remove(color);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        CommitCurrent();
        if (_profiles.Count == 0)
        {
            MessageBox.Show(this, "Добавьте хотя бы один профиль.", "FILIN");
            return;
        }

        try
        {
            _store.Save(_profiles);
            MessageBox.Show(this, $"Профили сохранены в:\n{_store.FilePath}", "FILIN", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось сохранить профили:\n" + ex.Message, "FILIN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CommitCurrent()
    {
        if (_current == null) return;
        _grid.CommitEdit(DataGridEditingUnit.Cell, true);
        _grid.CommitEdit(DataGridEditingUnit.Row, true);
        _current.Name = string.IsNullOrWhiteSpace(_profileName.Text) ? "Профиль" : _profileName.Text.Trim();
        _current.Exceptions = _colors
            .Where(x => x.R is >= 0 and <= 255 && x.G is >= 0 and <= 255 && x.B is >= 0 and <= 255)
            .Select(CloneColor).ToList();
    }

    private static RgbColor CloneColor(RgbColor source) => new() { Name = source.Name, R = source.R, G = source.G, B = source.B };
}
