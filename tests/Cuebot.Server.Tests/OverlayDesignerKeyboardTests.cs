namespace Cuebot.Server.Tests;

public sealed class OverlayDesignerKeyboardTests
{
    [NodeFact]
    public async Task Tab_reaches_layers_and_keyboard_selection_keeps_focus_for_the_next_command()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("common.js") + WidgetNode.Runtime("designer.js"), """
            await H.settle();
            const list = document.getElementById("layer-list");
            const row = () => list.children.at(-1);
            const reachable = row().getAttribute("tabindex") === 0;
            document.activeElement = row();
            let prevented = false;
            row().dispatch("keydown", {
              key: "Enter", target: row(), preventDefault() { prevented = true; }
            });
            const selected = row().getAttribute("aria-selected") === "true";
            const focused = document.activeElement === row();
            document.dispatch("keydown", { key: "ArrowRight", preventDefault() {} });
            const nudged = !document.getElementById("undo").disabled;
            return { reachable, prevented, selected, focused, nudged };
            """, """
            window.CUEBOT_DESIGNER = { editor: "fixture", overlayId: "overlay" };
            const listeners = {};
            document.addEventListener = (name, run) => { listeners[name] = run; };
            document.dispatch = (name, event) => listeners[name]?.(event);
            document.querySelectorAll = () => [];
            const create = document.createElement;
            document.createElement = function (tag) {
              const node = create(tag);
              node.focus = () => { document.activeElement = node; };
              return node;
            };
            fetch = async () => ({ json: async () => ({
              overlay: { name: "Synthetic", width: 800, height: 600, preview: "/preview",
                layers: [{ id: "title", name: "Title", type: "text", visible: true,
                  x: 10, y: 20, width: 100, height: 50, settings: {} }] }
            }) });
            """);

        foreach (var property in new[] { "reachable", "prevented", "selected", "focused", "nudged" })
            Assert.True((bool?)result[property] == true, property);
    }
}
