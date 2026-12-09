using Avalonia.Data.Converters;
using Cuebot.Core.Commands;

namespace Cuebot.App.Controls;

/// <summary>Chat roles as people write them ("VIP", not the enum's "Vip"), for role pickers.</summary>
public static class RoleText
{
    public static string Name(ChatPermission role) => role switch
    {
        ChatPermission.Vip => "VIP",
        _ => role.ToString(),
    };

    public static readonly FuncValueConverter<ChatPermission, string> Converter = new(Name);
}
