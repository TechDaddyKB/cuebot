using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>
/// Every page and sub-page of the main window shows a real view. A view model without a DataTemplate renders as a text block
/// with its type name, as the Stream Data page once did.
/// </summary>
public sealed class PageTemplateTests : IAsyncDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("cuebot-ui-pages-").FullName;
    private readonly AppHost _host;

    public PageTemplateTests() => _host = AppHost.Create(new AppPaths(_folder));

    [AvaloniaFact]
    public void Every_page_and_sub_page_has_a_view()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        CardPump.Pump();
        var missing = new List<string>();
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            CardPump.Pump();
            var subPages = Math.Max(1, page.SubPages.Count);
            for (var i = 0; i < subPages; i++)
            {
                if (page.HasSubPages)
                {
                    page.SubPageIndex = i;
                    CardPump.Pump();
                }
                // The fallback template shows the type's full name.
                missing.AddRange(window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && t.Text is { } text && text.StartsWith("Cuebot.", StringComparison.Ordinal) && text.EndsWith("ViewModel", StringComparison.Ordinal))
                    .Select(t => $"{page.Title}{(page.HasSubPages ? " › " + page.SubPages[i] : "")}: {t.Text}"));
            }
        }
        window.Close();
        Assert.Empty(missing.Distinct());
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        CardPump.Pump();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
