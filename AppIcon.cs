using System;
using System.Drawing;
using System.Linq;
using System.Reflection;

namespace KeyboardProfileManager;

/// <summary>
/// Loads the embedded application icon once so every window can share it.
/// </summary>
internal static class AppIcon
{
    public static Icon? Value { get; } = Load();

    private static Icon? Load()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var name = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("icon.ico", StringComparison.OrdinalIgnoreCase));
            if (name is null)
                return null;

            using var stream = asm.GetManifestResourceStream(name);
            return stream is null ? null : new Icon(stream);
        }
        catch
        {
            return null;
        }
    }
}
