using System.Windows.Controls;

namespace BoltAction.App;

/// <summary>The army builder's screen on the phone. What it does is in the Windows version's ArmyWindow.xaml.cs.</summary>
public partial class ArmyWindow
{
    private readonly TextBlock PointsText = new() { Class = "big" }, DiceText = new() { Class = "big" }, StatusText = new() { Class = "status" }, ChecksText = Ui.Body();
    private readonly ProgressBar PointsBar = new(), DiceBar = new();
    private readonly TextBox PointsLimit = new() { Tag = "any", MaxLength = 5, Digits = true, ToolTip = "The points limit: any number. Empty means no limit" }, DiceLimit = new() { Tag = "any", MaxLength = 5, Digits = true, ToolTip = "The most order dice: any number. Empty means no limit" };
    private readonly ListBox ArmyList = new() { Class = "grow" }, SourceList = new() { Class = "grow" };
    private readonly ContentControl FormHeader = Ui.Header("", "AmberBrush"), ChecksHeader = Ui.Header("CHECKS", "MintBrush");
    private readonly StackPanel FormPanel = Ui.Box("form");
    private readonly ComboBox SourceBox = new() { ToolTip = "An army book, or units from your other army files" }, SlotBox = new() { ToolTip = "What kind of unit" };
    private readonly TextBox FindBox = new() { Tag = "Find a unit" };
    private ScrollViewer FormScroll = null!;
    private Button UndoTile = null!, CopyButton = null!, UpButton = null!, DownButton = null!, RemoveButton = null!;

    /// <summary>Builds the screen with the controls that the shared code looks for.</summary>
    private void InitializeComponent()
    {
        foreach (var box in new[] { PointsLimit, DiceLimit })
        {
            box.TextChanged += Limit_TextChanged;
            box.LostKeyboardFocus += Limit_Done;
        }
        ArmyList.SelectionChanged += ArmyList_SelectionChanged;
        SourceBox.SelectionChanged += Source_Changed;
        SlotBox.SelectionChanged += Slot_Changed;
        FindBox.TextChanged += Find_Changed;
        SourceList.MouseDoubleClick += SourceList_DoubleClick;
        SourceList.TapIsDouble = () => false;
        UndoTile = Ui.Tile("undo", "UNDO", "SandBrush", Undo_Click);
        CopyButton = Ui.Button("Duplicate", Copy_Click);
        UpButton = Ui.Button("Up", Up_Click, null, "Move up, into the platoon above when it is the first");
        DownButton = Ui.Button("Down", Down_Click, null, "Move down, into the platoon below when it is the last");
        RemoveButton = Ui.Button("Remove", Remove_Click);
        FormScroll = Ui.Scroll(FormPanel, "grow");

        Tabs pages = null!;
        pages = Ui.Tabs("pages",
            Ui.Tab("List", "page", ArmyList, Ui.Box("row", Ui.Button("Add platoon", AddPlatoon_Click), CopyButton, UpButton, DownButton, RemoveButton)),
            Ui.Tab("Change", "page", FormHeader, FormScroll),
            Ui.Tab("Add", "page", SourceBox, Ui.Box("pair", FindBox, SlotBox), SourceList, Ui.Box("answers", Ui.Button("Add to the platoon", (sender, e) =>
            {
                // The list is on another page, so it has to be said that something was added to it
                var before = ArmyList.Items.Count;
                Add_Click(sender, e);
                if (ArmyList.Items.Count > before && ArmyList.SelectedItem is ArmyLine a) StatusText.Text = $"{a.Name} is added to the list.";
            }, "main"))),
            Ui.Tab("Checks", "page", ChecksHeader, Ui.Scroll(ChecksText, "grow card")));
        // A line that is tapped twice is there to be changed
        var chosen = -1;
        ArmyList.Tapped += () => { if (chosen == ArmyList.SelectedIndex) pages.Selected = 1; chosen = ArmyList.SelectedIndex; };

        Content = Ui.Box("root editor",
            Ui.Box("strip", Ui.Tile("new", "NEW", "AmberBrush", New_Click), Ui.Tile("open", "OPEN", "AmberBrush", Open_Click), Ui.Tile("import", "IMPORT", "AmberBrush", Import_Click), Ui.Tile("save", "SAVE", "CyanBrush", Save_Click),
                Ui.Tile("saveas", "SAVE AS", "CyanBrush", SaveAs_Click), Ui.Tile("export", "EXPORT", "CyanBrush", Export_Click), UndoTile),
            Ui.Box("deck", Ui.Box("meter", Ui.Label("POINTS"), Ui.Box("of", PointsText, PointsLimit), PointsBar), Ui.Box("meter", Ui.Label("ORDER DICE"), Ui.Box("of", DiceText, DiceLimit), DiceBar)),
            pages, StatusText);
    }
}
