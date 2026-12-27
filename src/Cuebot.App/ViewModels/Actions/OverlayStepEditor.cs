using Cuebot.Core.Overlays;

namespace Cuebot.App.ViewModels.Actions;

public sealed partial class SubActionItemViewModel
{
    // Re-read the design list on selection, including layers created while this action was open.
    public IReadOnlyList<ParameterViewModel> EditorParameters
    {
        get
        {
            if (Handler is not OverlayStep step) return Parameters;
            var settings = Definition.Parameters;
            var target = Parameters[0].Descriptor;
            var picker = step.Picker(target, settings.GetValueOrDefault(target.Key, ""));
            return [ParameterViewModel.Create(picker, settings, OnParameterChanged),
                .. Parameters.Skip(1).Where(p => ShowSetting(p.Descriptor.Key))];
        }
    }

    private bool ShowSetting(string key)
    {
        var settings = Definition.Parameters;
        var kind = settings.GetValueOrDefault("kind", "Text");
        var mode = settings.GetValueOrDefault("mode", "Show");
        return Handler switch
        {
            LayerStep => key switch
            {
                "text" => mode == "Text",
                "color" => mode == "Colour",
                "media" => mode is "Image" or "Video",
                "save" => mode is not ("Read" or "Reset"),
                "mode" => true,
                _ => mode == "Move or resize",
            },
            ShowOnceStep => key switch
            {
                "text" or "color" or "fontSize" => kind == "Text",
                "media" => kind is "Image" or "Video" or "Sound",
                "youtube" => kind == "YouTube",
                "volume" or "start" => kind is "Video" or "Sound" or "YouTube",
                "loop" => kind is "Video" or "Sound",
                "timeout" => settings.GetValueOrDefault("wait") == "true",
                "position" or "x" or "y" or "width" or "height" => kind != "Sound",
                _ => true,
            },
            StopOnceStep => key != "item" || settings.GetValueOrDefault("which") != "All",
            _ => true,
        };
    }

    private ParameterViewModel Editor(Core.Actions.ParameterDescriptor d)
    {
        var changesForm = Handler is OverlayStep && d.Key is "kind" or "mode" or "wait" or "which";
        var editor = ParameterViewModel.Create(d, Definition.Parameters, () =>
        {
            OnParameterChanged();
            if (changesForm) OnPropertyChanged(nameof(EditorParameters));
        }, Definition.Type);
        if (Handler is OverlayStep overlay && d.Key == "media" && editor is TextParameterViewModel text)
            text.OverlayAssets = overlay.Assets;
        return editor;
    }
}
