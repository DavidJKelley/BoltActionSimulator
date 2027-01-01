using System.Windows.Controls;

namespace BoltAction.App;

/// <summary>The scenario builder's screen on the phone. What it does is in the Windows version's FieldWindow.xaml.cs.</summary>
public partial class FieldWindow
{
    private readonly TextBlock GoalText = Ui.Hint(""), StatusText = new() { Class = "status" }, HintText = new() { Class = "hintbar" }, ChecksText = Ui.Body();
    private readonly ComboBox TypeBox = new() { ToolTip = "How the game is won. The objectives and zones that a type needs are put on the table; Undo takes them back" };
    private readonly ComboBox ShapeBox = new() { ToolTip = "The shape of the next area you draw. Hedges, walls and roads run from end to end" }, SnapBox = new() { ToolTip = "The grid that pieces jump to" };
    private readonly WrapPanel Palette = new() { Class = "palette" };
    private readonly ListBox PieceList = new() { Class = "grow" };
    private readonly DesignView Table = new() { Class = "table", Fingers = "{\"u\":1.3,\"edit\":1}" };
    private readonly ContentControl FormHeader = Ui.Header("", "AmberBrush"), ChecksHeader = Ui.Header("CHECKS", "MintBrush");
    private readonly StackPanel FormPanel = Ui.Box("form");
    private ScrollViewer FormScroll = null!;
    private Button UndoTile = null!, CopyTile = null!, MirrorTile = null!, RemoveTile = null!;

    private void InitializeComponent()
    {
        TypeBox.SelectionChanged += Type_Changed;
        ShapeBox.SelectionChanged += Shape_Changed;
        SnapBox.SelectionChanged += Snap_Changed;
        PieceList.SelectionChanged += PieceList_SelectionChanged;
        UndoTile = Ui.Tile("undo", "UNDO", "SandBrush", Undo_Click);
        CopyTile = Ui.Button("Duplicate", Copy_Click, null, "Put a copy beside it");
        MirrorTile = Ui.Button("Mirror", Mirror_Click, null, "Put a copy on the opposite side of the table, turned half around, so that both sides get the same");
        RemoveTile = Ui.Button("Remove", Remove_Click, null, "Take it off the table");
        FormScroll = Ui.Scroll(FormPanel, "grow");

        Content = Ui.Box("root editor",
            Ui.Box("strip", Ui.Tile("new", "NEW", "AmberBrush", New_Click), Ui.Tile("open", "OPEN", "AmberBrush", Open_Click), Ui.Tile("save", "SAVE", "CyanBrush", Save_Click), Ui.Tile("saveas", "SAVE AS", "CyanBrush", SaveAs_Click), UndoTile),
            Ui.Tabs("pages",
                Ui.Tab("Table", "battle", HintText, Ui.Box("board", Table), Ui.Box("row", CopyTile, MirrorTile, RemoveTile), Ui.Box("pair", ShapeBox, SnapBox), Palette),
                Ui.Tab("Change", "page", FormHeader, FormScroll),
                Ui.Tab("Pieces", "page", PieceList),
                Ui.Tab("Game", "page", Ui.Label("GAME TYPE"), TypeBox, GoalText, ChecksHeader, Ui.Scroll(ChecksText, "grow card"))),
            StatusText);
    }
}
