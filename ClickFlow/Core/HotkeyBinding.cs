namespace ClickFlow.Core;

public enum HotkeyAction { Record, Play, Stop, AutoClick, Capture }

[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Control = 2, Shift = 4 }

public readonly record struct HotkeyBinding(int Key, HotkeyModifiers Modifiers = HotkeyModifiers.None)
{
    private const HotkeyModifiers AllowedModifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift;

    internal bool IsValid => Key is >= 8 and <= 254 &&
        // Tab is used for navigation. Escape is the playback stop and F12 is reserved for the debugger.
        Key is not (0x09 or 0x1B or 0x5B or 0x5C or 0x7B or 0xE5) &&
        !(Key == 0x73 && Modifiers.HasFlag(HotkeyModifiers.Alt)) &&
        !(Key == 0x2E && Modifiers.HasFlag(HotkeyModifiers.Control | HotkeyModifiers.Alt)) &&
        !KeyNames.IsModifier(Key) && (Modifiers & ~AllowedModifiers) == 0 &&
        (Key is >= 0x70 and <= 0x87 || (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt)) != 0) &&
        (Modifiers != HotkeyModifiers.Control || Key is not ('F' or 'H' or 'O' or 'S'));

    internal static HotkeyBinding Default(HotkeyAction action) => new(0x70 + (int)action);

    public override string ToString()
    {
        var control = (Modifiers & HotkeyModifiers.Control) != 0 ? "Ctrl+" : "";
        var alt = (Modifiers & HotkeyModifiers.Alt) != 0 ? "Alt+" : "";
        var shift = (Modifiers & HotkeyModifiers.Shift) != 0 ? "Shift+" : "";
        return control + alt + shift + KeyNames.GetName(Key);
    }

    internal static HotkeyModifiers Modifier(int key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => HotkeyModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => HotkeyModifiers.Control,
        0x12 or 0xA4 or 0xA5 => HotkeyModifiers.Alt,
        _ => HotkeyModifiers.None
    };
}

internal sealed class HotkeyChordState
{
    private readonly HashSet<int> _pressed = [];

    public HotkeyModifiers Modifiers { get; private set; }

    public void Update(int key, bool down)
    {
        var modifier = HotkeyBinding.Modifier(key);
        if (modifier == HotkeyModifiers.None)
        {
            return;
        }

        if (down)
        {
            _pressed.Add(key);
            Modifiers |= modifier;
        }
        else
        {
            _pressed.Remove(key);
            if (!_pressed.Any(pressed => HotkeyBinding.Modifier(pressed) == modifier))
            {
                Modifiers &= ~modifier;
            }
        }
    }

    public void Reset(bool readCurrent = false)
    {
        _pressed.Clear();
        Modifiers = HotkeyModifiers.None;
        if (readCurrent)
        {
            foreach (var key in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 })
            {
                if (NativeMethods.GetAsyncKeyState(key) < 0)
                {
                    Update(key, true);
                }
            }
        }
    }
}
