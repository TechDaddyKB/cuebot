using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cuebot.App.ViewModels;

/// <summary>A page in the main navigation.</summary>
public abstract class PageViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;

    private string _badge = "";

    /// <summary>A short count shown next to the page in the sidebar (e.g. changes waiting for approval); "" for none.</summary>
    public string Badge
    {
        get => _badge;
        set
        {
            if (SetProperty(ref _badge, value ?? "")) OnPropertyChanged(nameof(HasBadge));
        }
    }

    public bool HasBadge => _badge.Length > 0;

    /// <summary>Sub-pages the section list shows under this page while it is open (the page shows one at a time).</summary>
    public virtual IReadOnlyList<string> SubPages => [];

    public bool HasSubPages => SubPages.Count > 0;

    /// <summary>The sub-page shown (index into <see cref="SubPages"/>).</summary>
    public virtual int SubPageIndex
    {
        get => 0;
        set { }
    }

    /// <summary>The name of the sub-page shown ("" for pages without sub-pages).</summary>
    public string SubPageTitle => HasSubPages ? SubPages[Math.Clamp(SubPageIndex, 0, SubPages.Count - 1)] : "";

    /// <summary>Cards made from this page's own data (a list of services); the fixed ones are in <see cref="CardCatalog"/>.</summary>
    public virtual IEnumerable<CardEntry> OwnCards => [];

    /// <summary>The page does not show this card now (nothing is connected, not on this system): the jump box leaves it out.</summary>
    public virtual bool HidesCard(string id) => false;

    /// <summary>
    /// For pages whose sub-pages are the tabs of a hidden tab strip: <paramref name="tabs"/> lists the sub-pages shown
    /// with their tab index (tabs hidden in this host are left out).
    /// </summary>
    protected static int SubPageOf(IReadOnlyList<(string Name, int Tab)> tabs, int selectedTab) =>
        Math.Max(0, tabs.ToList().FindIndex(t => t.Tab == selectedTab));

    /// <summary>Called when the window moves to another page; pages close their dialogs here.</summary>
    public virtual void OnLeft()
    {
    }

    /// <summary>Called when the window moves to this page.</summary>
    public virtual void OnEntered()
    {
    }

    /// <summary>Services raise events on background threads; view models update on the UI thread.</summary>
    protected internal static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }
}
