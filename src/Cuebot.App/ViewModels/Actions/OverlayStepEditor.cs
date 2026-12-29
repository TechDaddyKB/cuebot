using System.Collections.ObjectModel;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Wheels;

namespace Cuebot.App.ViewModels.Actions;

public sealed partial class SubActionItemViewModel
{
    private readonly ObservableCollection<ParameterViewModel> _shown = [];

    // Re-read the design list on selection, including layers created while this action was open. The list on screen
    // changes in place, so the setting being used keeps the keyboard.
    public IReadOnlyList<ParameterViewModel> EditorParameters
    {
        get
        {
            if (Handler is not (OverlayStep or WheelStep)) return Parameters;
            var settings = Definition.Parameters;
            var target = Parameters[0].Descriptor;
            var value = settings.GetValueOrDefault(target.Key, "");
            var descriptor = Handler is WheelStep wheel ? wheel.Picker(target, value) : ((OverlayStep)Handler).Picker(target, value);
            var picker = ParameterViewModel.Create(descriptor, settings, OnParameterChanged);
            if (_shown.Count == 0) _shown.Add(picker);
            else if (!((ChoiceParameterViewModel)_shown[0]).Options.SequenceEqual(((ChoiceParameterViewModel)picker).Options)) _shown[0] = picker;
            var at = 1;
            foreach (var p in Parameters.Skip(1))
            {
                var shown = at < _shown.Count && _shown[at] == p;
                if (ShowSetting(p.Descriptor.Key))
                {
                    if (!shown) _shown.Insert(at, p);
                    at++;
                }
                else if (shown) _shown.RemoveAt(at);
            }
            return _shown;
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
        editor.Names = Definition.Names;
        if (Handler is OverlayStep overlay && d.Key == "media" && editor is TextParameterViewModel text)
            text.OverlayAssets = overlay.Assets;
        return editor;
    }
}
