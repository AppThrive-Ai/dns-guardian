using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace DnsGuardian.App.Controls;

/// <summary>
/// A card that leads somewhere when it is chosen: the Windows Community Toolkit's
/// <see cref="SettingsCard"/> with its arrow, and with an automation peer that can be
/// invoked.
/// </summary>
/// <remarks>
/// The toolkit's own card says to UI Automation that it can be invoked and then does
/// not provide the means: an Invoke from a screen reader or a test tool failed with
/// "no such interface" (local build 0.1.715.0, toolkit 8.3.261208 on Windows App SDK
/// 2.7). A pointer click and the keyboard were not affected. This class changes
/// nothing else about the card, and copies none of the toolkit's source.
/// </remarks>
public sealed partial class PageLinkCard : SettingsCard
{
    /// <summary>Creates the card, with its arrow.</summary>
    public PageLinkCard()
    {
        IsClickEnabled = true;

        // A click or a tap does not put the keyboard focus on the card: the card leads
        // to another page and is hidden a moment later, and the focus then goes to
        // Back. Where Back had the focus already, the focus now simply stays there,
        // and the window knows it has to tell a screen reader where Back leads. Before
        // this the focus went to the card and straight back to Back, which Narrator
        // did not take for a move, so it read nothing of Back (acceptance run on build
        // 0.1.1168.0, draft 28). Tab, Enter and Space are not affected.
        AllowFocusOnInteraction = false;
        Click += (_, routedEventArguments) => Chosen?.Invoke(this, routedEventArguments);
    }

    /// <summary>
    /// The card was chosen: by a click, by Enter or Space, or by an Invoke from UI
    /// Automation.
    /// </summary>
    public event RoutedEventHandler? Chosen;

    /// <summary>
    /// Gives the card the keyboard focus from the window's own code, as when a page is
    /// shown.
    /// </summary>
    /// <param name="isFocusRectangleWanted">
    /// True when the person last used the keyboard: the focus rectangle is then drawn.
    /// Otherwise the card has the focus without it.
    /// </param>
    /// <returns>True when the card has the focus afterwards.</returns>
    /// <remarks>
    /// Focus without the rectangle is focus "from the pointer" to Windows, and the card
    /// refuses that while <see cref="UIElement.AllowFocusOnInteraction"/> is off, which
    /// it is so that a click does not move the focus (see the constructor). On build
    /// 0.1.1176.0 the card asked this way did not take the focus, and took it when UI
    /// Automation asked. The setting is lifted for this one call.
    /// </remarks>
    public bool TakeFocus(bool isFocusRectangleWanted)
    {
        if (isFocusRectangleWanted)
        {
            return Focus(FocusState.Keyboard);
        }

        AllowFocusOnInteraction = true;
        try
        {
            return Focus(FocusState.Pointer);
        }
        finally
        {
            AllowFocusOnInteraction = false;
        }
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new PageLinkCardAutomationPeer(this);
    }

    private void ChooseFromAutomation()
    {
        if (IsEnabled)
        {
            Chosen?.Invoke(this, new RoutedEventArgs());
        }
    }

    /// <summary>
    /// What a screen reader is told about the card: a button, named by the card's
    /// title, described by the card's description, that can be invoked.
    /// </summary>
    private sealed partial class PageLinkCardAutomationPeer(PageLinkCard owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        public void Invoke()
        {
            owner.ChooseFromAutomation();
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Button;
        }

        protected override string GetClassNameCore()
        {
            return nameof(SettingsCard);
        }

        protected override string GetNameCore()
        {
            string nameSetOnTheCard = base.GetNameCore();
            return nameSetOnTheCard.Length > 0 ? nameSetOnTheCard : owner.Header as string ?? string.Empty;
        }

        protected override string GetFullDescriptionCore()
        {
            string descriptionSetOnTheCard = base.GetFullDescriptionCore();
            return descriptionSetOnTheCard.Length > 0 ? descriptionSetOnTheCard : owner.Description as string ?? string.Empty;
        }

        protected override object? GetPatternCore(PatternInterface patternInterface)
        {
            return patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);
        }
    }
}
