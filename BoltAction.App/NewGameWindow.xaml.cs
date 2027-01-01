using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using BoltAction.Core;
using MfflManager.Theming;
using Microsoft.Win32;

namespace BoltAction.App;

/// <summary>The files a game is made of. With a seed, the dice fall the same way every time.</summary>
public sealed record GameSetup(string Mine, string Enemy, string Field, int? Seed = null, VictoryCondition? GameType = null)
{
    /// <summary>The battlefield with the game type that was chosen for it.</summary>
    public Battlefield LoadField() => Load(Field, GameType);

    /// <summary>Loads a battlefield as another game type, or as it is in the file.</summary>
    public static Battlefield Load(string path, VictoryCondition? type)
    {
        var field = Battlefield.Load(path);
        return type is null ? field : Battlefield.Read(System.Xml.Linq.XElement.Parse(GameTypes.Set(File.ReadAllText(path), type)));
    }
}

/// <summary>An army or battlefield file in the lists; one with a mistake is shown with the mistake.</summary>
public sealed class FileRow
{
    /// <summary>The file.</summary>
    public string FilePath { get; }
    /// <summary>The name in the list.</summary>
    public string Name { get; }
    /// <summary>The line below the name, or what is wrong with the file.</summary>
    public string Detail { get; }
    /// <summary>The army, if it is one without mistakes.</summary>
    public Army? Army { get; }
    /// <summary>The battlefield, if it is one without mistakes.</summary>
    public Battlefield? Field { get; }
    /// <summary>The file can be used.</summary>
    public bool Ok => Army is not null || Field is not null;
    /// <summary>Red for a mistake.</summary>
    public Brush DetailBrush => UnitRow.Theme(Ok ? "DimBrush" : "RoseBrush");

    /// <summary>By name, with 2 before 10.</summary>
    public static readonly IComparer<string> InOrder = Comparer<string>.Create((a, b) => string.Compare(Padded(a), Padded(b), StringComparison.OrdinalIgnoreCase));

    private static string Padded(string path) => System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(path), "[0-9]+", m => m.Value.PadLeft(6, '0'));

    /// <summary>Reads the file to find out.</summary>
    public FileRow(string path, bool army)
    {
        FilePath = path;
        Name = Path.GetFileName(path);
        try
        {
            if (army)
            {
                Army = ArmyFile.Load(path);
                Name = Army.Name;
                Detail = $"{Army.Points} points · {Army.Units.Count(u => u.SpotterFor is null)} order dice" + (Army.Warnings.Count > 0 ? $" · {Army.Warnings.Count} warning(s)" : "");
            }
            else
            {
                Field = Battlefield.Load(path);
                Name = Field.Name;
                Detail = $"{GameTypes.Name(Field.Scenario.Victory)} · {Field.Width:0} x {Field.Height:0} inches";
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or XmlException) { Detail = ex.Message; }
    }

    /// <summary>KeyPositions as "Key positions".</summary>
    public static string Spaced(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLower(c) : c.ToString()));
}

/// <summary>Chooses both armies and the battlefield from the Data folder, and adds new files to it.</summary>
public partial class NewGameWindow : Window
{
    private static string Armies => Path.Combine(App.DataFolder, "Armies");
    private static string Fields => Path.Combine(App.DataFolder, "Battlefields");

    /// <summary>What the player chose; null before the start.</summary>
    public GameSetup? Setup { get; private set; }

    /// <summary>Opens with the choices of the last game.</summary>
    public NewGameWindow(GameSetup? last)
    {
        InitializeComponent();
        var note = new TextBlock();
        var skill = SettingsWindow.SkillBox(note);
        SkillPanel.Children.Add(skill);
        Closed += (_, _) => AppSettings.Current.Save();
        TypeBox.ItemsSource = GameTypeChoice.All("As the battlefield has it", dice: true);
        TypeBox.SelectedIndex = 0;
        Fill(last?.Mine, last?.Enemy, last?.Field);
    }

    /// <summary>Fills the lists from the folders and selects what was chosen before.</summary>
    private void Fill(string? mine, string? enemy, string? field)
    {
        static List<FileRow> Rows(string folder, bool army)
        {
            Directory.CreateDirectory(folder);
            return Directory.GetFiles(folder, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, army)).ToList();
        }
        static void Show(ListBox list, List<FileRow> rows, string? select, int otherwise)
        {
            list.ItemsSource = rows;
            list.SelectedItem = rows.FirstOrDefault(r => r.FilePath == select) ?? rows.ElementAtOrDefault(otherwise) ?? rows.FirstOrDefault();
        }
        var armies = Rows(Armies, true);
        Show(MineList, armies, mine, 0);
        Show(EnemyList, armies, enemy, 1);
        Show(FieldList, Rows(Fields, false), field, 0);
        ShowChoice();
    }

    private void Changed(object sender, SelectionChangedEventArgs e) => ShowChoice();

    /// <summary>Describes what is selected, and allows the start when it fits together.</summary>
    private void ShowChoice()
    {
        var (mine, enemy, field) = (MineList.SelectedItem as FileRow, EnemyList.SelectedItem as FileRow, FieldList.SelectedItem as FileRow);
        MineText.Text = Describe(mine);
        EnemyText.Text = Describe(enemy);
        var type = GameTypeChoice.Of(TypeBox);
        var roll = GameTypeChoice.IsDice(TypeBox);
        Battlefield? f = null;
        try { f = field?.Field is null ? null : GameSetup.Load(field.FilePath, type); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or XmlException) { }
        Map.Field = f;
        Map.InvalidateVisual();
        GoalText.Text = f is null ? "" : roll ? "One of the rulebook's six battle scenarios, rolled when the game starts." : GameTypes.Goal(f.Scenario.Victory);
        FieldText.Text = f is not null
            ? (type is null && !roll ? f.Description + "\n" : "") + $"{FileRow.Spaced(f.Scenario.Deployment.ToString())}, {f.Scenario.Turns} turns" +
              (f.Scenario.ExtraTurnOn <= 6 ? $" and one more on {f.Scenario.ExtraTurnOn}+" : "") + ". Your zone is blue."
            : field?.Detail ?? "";
        StartButton.IsEnabled = mine?.Ok == true && enemy?.Ok == true && f is not null;
        Message.Text = StartButton.IsEnabled ? $"Files are kept in {App.DataFolder}" : "Choose two armies and a battlefield without mistakes.";
    }

    private static string Describe(FileRow? r)
    {
        if (r?.Army is not { } a) return r?.Detail ?? "";
        var lines = a.Warnings.Select(w => "⚠ " + w).ToList();
        foreach (var p in a.Units.GroupBy(u => u.Platoon))
        {
            lines.Add(p.Key.ToUpperInvariant());
            lines.AddRange(p.Select(u => $"   {u.Name} ({u.Quality}, {(u.IsVehicle ? $"{u.DamageValue}+" : u.Strength == 1 ? "1 man" : $"{u.Strength} men")}) {u.Points}"));
        }
        return string.Join("\n", lines);
    }

    private void AddMine_Click(object sender, RoutedEventArgs e)
    {
        if (Import(true) is { } path) Fill(path, Selected(EnemyList), Selected(FieldList));
    }

    private void AddEnemy_Click(object sender, RoutedEventArgs e)
    {
        if (Import(true) is { } path) Fill(Selected(MineList), path, Selected(FieldList));
    }

    private void AddField_Click(object sender, RoutedEventArgs e)
    {
        if (Import(false) is { } path) Fill(Selected(MineList), Selected(EnemyList), path);
    }

    private void EditMine_Click(object sender, RoutedEventArgs e) => Design(new ArmyWindow(Selected(MineList)), MineList);
    private void NewMine_Click(object sender, RoutedEventArgs e) => Design(new ArmyWindow(null), MineList);
    private void EditEnemy_Click(object sender, RoutedEventArgs e) => Design(new ArmyWindow(Selected(EnemyList)), EnemyList);
    private void NewEnemy_Click(object sender, RoutedEventArgs e) => Design(new ArmyWindow(null), EnemyList);
    private void EditField_Click(object sender, RoutedEventArgs e) => Design(new FieldWindow(Selected(FieldList)), FieldList);
    private void NewField_Click(object sender, RoutedEventArgs e) => Design(new FieldWindow(null), FieldList);

    /// <summary>Opens a designer, then reads the files again and selects the one saved there.</summary>
    private void Design(EditorWindow editor, ListBox list)
    {
        editor.Owner = this;
        editor.ShowDialog();
        string? For(ListBox l) => l == list && editor.SavedPath is { } saved ? saved : Selected(l);
        Fill(For(MineList), For(EnemyList), For(FieldList));
    }

    private static string? Selected(ListBox list) => (list.SelectedItem as FileRow)?.FilePath;

    /// <summary>Checks a file and copies it into the Data folder, so that it is there next time.</summary>
    private string? Import(bool army)
    {
        var dialog = new OpenFileDialog { Filter = army ? "Army files and printed lists (*.xml;*.pdf)|*.xml;*.pdf" : "XML files (*.xml)|*.xml", Title = army ? "Upload an army" : "Upload a battlefield" };
        if (dialog.ShowDialog(this) != true) return null;
        if (army && Path.GetExtension(dialog.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return ImportList(dialog.FileName);
        var row = new FileRow(dialog.FileName, army);
        if (!row.Ok)
        {
            HelmDialog.Show(this, row.Detail, "The file has a mistake", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        var target = Path.Combine(army ? Armies : Fields, Path.GetFileName(dialog.FileName));
        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase)) return target;
        if (File.Exists(target) && HelmDialog.Show(this, $"{Path.GetFileName(target)} is already in the list. Replace it?", "Replace file",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return null;
        try { File.Copy(dialog.FileName, target, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(this, ex.Message, "The file could not be copied", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
        return target;
    }

    /// <summary>Makes an army file from a list that another army builder printed.</summary>
    private string? ImportList(string pdf)
    {
        if (ListFile.Read(this, pdf) is not { } list) return null;
        var name = (string?)list.Army.Attribute("name") ?? "Imported army";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        // An army that is there already stays as it is
        var target = Path.Combine(Armies, Free(name.Trim()) + ".xml");
        try { EditDocument.Unsaved(list.Army).Save(target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(this, ex.Message, "The army could not be saved", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
        ListFile.Tell(this, list);
        return target;

        static string Free(string wanted) => Templates.Unique(wanted, Directory.GetFiles(Armies, "*.xml").Select(Path.GetFileNameWithoutExtension));
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        Setup = new(Selected(MineList)!, Selected(EnemyList)!, Selected(FieldList)!, GameType: GameTypeChoice.Settle(TypeBox));
        DialogResult = true;
    }
}
