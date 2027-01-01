using System.Windows.Controls;

namespace BoltAction.App;

/// <summary>The screen for play over the internet on the phone. What it does is in the Windows version's OnlineWindow.xaml.cs.</summary>
public partial class OnlineWindow
{
    private readonly TextBox NameBox = new() { MaxLength = 40, Tag = "What the other player sees" }, ServerBox = new() { Tag = "https://…", ToolTip = "The address of the Bolt Action API. Both players need the same one" };
    private readonly TextBox CodeBox = new() { MaxLength = 12, Tag = "ABCD-EFGH", Capitals = true }, CodeText = new() { IsReadOnly = true, Class = "code" };
    private readonly TextBlock IdText = Ui.Hint(""), StatusText = new() { Class = "status" }, WaitTitle = new() { Class = "title" }, WaitHint = Ui.Body();
    private readonly ComboBox ArmyBox = new(), FieldBox = new(), TimeBox = new(), TypeBox = new() { ToolTip = "How the game is won. Any type can be played on any battlefield" };
    private StackPanel Choices = null!, Ways = null!, ResumePanel = null!, Resumes = null!, Waiting = null!;
    private Button CopyButton = null!;

    /// <summary>Builds the screen with the controls that the shared code looks for.</summary>
    private void InitializeComponent()
    {
        Title = "Play a person";
        CopyButton = Ui.Button("Copy the code", Copy_Click);
        Resumes = Ui.Box("resumes");
        ResumePanel = Ui.Box("stackup", Ui.Header("YOUR OPEN GAMES", "MintBrush"), Resumes);
        ResumePanel.Visibility = Visibility.Collapsed;
        Choices = Ui.Box("form", Ui.Header("YOU", "CyanBrush"), Ui.Label("YOUR NAME"), NameBox, Ui.Label("SERVER"), ServerBox, IdText, Ui.Label("YOUR ARMY"), ArmyBox,
            Ui.Header("THE GAME YOU OFFER", "AmberBrush"), Ui.Label("BATTLEFIELD"), FieldBox, Ui.Label("GAME TYPE"), TypeBox, Ui.Label("TIME FOR EACH DECISION"), TimeBox,
            Ui.Hint("When a player takes longer, the other one can claim the win. The battlefield, time and rule settings are those of the player who offers the game."));
        Ways = Ui.Box("form", ResumePanel, Ui.Header("PLAY SOMEBODY YOU KNOW", "VioletBrush"), Ui.Body("Get a code and send it to the other player, or enter the code you were sent."),
            Ui.Button("Get a code", Invite_Click, "main"), Ui.Box("pair", CodeBox, Ui.Button("Join with this code", Join_Click)),
            Ui.Header("PLAY WHOEVER IS THERE", "VioletBrush"), Ui.Body("You play the person who has waited longest. If nobody is waiting, you wait for the next one. Army points are shown but not matched."),
            Ui.Button("I can play now", Available_Click, "main"));
        Waiting = Ui.Box("waiting", WaitTitle, CodeText, WaitHint, new Border { Class = "busybar" }, Ui.Box("row", CopyButton, Ui.Button("Withdraw", Withdraw_Click)));
        Waiting.Visibility = Visibility.Collapsed;
        Content = Ui.Box("page flush", Ui.Scroll(Ui.Box("stackup", Waiting, Choices, Ways), "grow"), StatusText);
    }
}
