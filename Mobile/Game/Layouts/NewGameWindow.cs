using System.Windows.Controls;

namespace BoltAction.App;

/// <summary>The screen for a new game on the phone. What it does is in the Windows version's NewGameWindow.xaml.cs.</summary>
public partial class NewGameWindow
{
    private readonly ListBox MineList = new() { Class = "grow" }, EnemyList = new() { Class = "grow" }, FieldList = new() { Class = "grow" };
    private readonly TextBlock MineText = Ui.Body(), EnemyText = Ui.Body(), GoalText = new() { Class = "goal" }, FieldText = Ui.Hint(""), Message = Ui.Hint("");
    private readonly ComboBox TypeBox = new() { ToolTip = "How the game is won. Any type can be played on any battlefield; the objectives it needs are put on the map" };
    private readonly TableView Map = new() { Class = "map" };
    private readonly StackPanel SkillPanel = Ui.Box("labelled", Ui.Label("THE COMPUTER PLAYS"));
    private Button StartButton = null!;

    private void InitializeComponent()
    {
        Title = "New game";
        foreach (var list in new[] { MineList, EnemyList, FieldList }) list.SelectionChanged += Changed;
        TypeBox.SelectionChanged += Changed;
        StartButton = Ui.Button("Start the battle", Start_Click, "main");

        static StackPanel Files(RoutedEventHandler add, RoutedEventHandler edit, RoutedEventHandler make) =>
            Ui.Box("row", Ui.Button("Upload…", add, null, "Add an army file, or a list printed as PDF by Warlord's army builder or Easy Army"), Ui.Button("Edit…", edit), Ui.Button("New…", make));

        Content = Ui.Box("page flush",
            Ui.Tabs("top",
                Ui.Tab("Your army", "page", MineList, Files(AddMine_Click, EditMine_Click, NewMine_Click), Ui.Scroll(MineText, "card part")),
                Ui.Tab("Computer", "page", SkillPanel, EnemyList, Files(AddEnemy_Click, EditEnemy_Click, NewEnemy_Click), Ui.Scroll(EnemyText, "card part")),
                Ui.Tab("Battlefield", "page", FieldList, Files(AddField_Click, EditField_Click, NewField_Click), Map, Ui.Box("labelled", Ui.Label("GAME TYPE"), TypeBox), GoalText, FieldText)),
            Ui.Box("answers", StartButton));
    }
}
