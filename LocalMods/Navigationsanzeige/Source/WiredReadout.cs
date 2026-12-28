using Barotrauma;
using Barotrauma.Items.Components;

namespace Navigationsanzeige;

internal readonly record struct HudValue(string Label, string Value);

internal static class WiredReadout
{
    private static readonly Identifier ModuleId = "navsignalmodule".ToIdentifier();
    private static readonly Identifier MemoryName = "MemoryComponent".ToIdentifier();
    private static readonly Identifier ValueProperty = "Value".ToIdentifier();
    private static readonly string[] Inputs = ["wert_1", "wert_2", "wert_3", "wert_4", "wert_5", "wert_6"];

    // null hides the panel. An empty array identifies a connected, unused module.
    public static HudValue[]? Read(Item terminal)
    {
        var link = terminal.Connections?.Find(pin => pin.Name == "current_position_x" && pin.IsOutput);
        if (link == null) return null;
        var modules = link.Recipients
            .Where(pin => pin.Name == "terminal_in" && !pin.Item.Removed && pin.Item.Prefab.Identifier == ModuleId)
            .Select(pin => pin.Item)
            .OrderBy(item => item.ID);
        List<HudValue>? values = null;
        foreach (var module in modules)
        {
            values ??= new();
            var memory = module.GetComponentByName(MemoryName);
            string[]? names = null;
            if (memory != null && memory.SerializableProperties.TryGetValue(ValueProperty, out var property)
                && property.GetValue(memory) is string settings)
                names = settings.Split(';');
            for (int i = 0; i < Inputs.Length; i++)
            {
                var input = module.Connections?.Find(pin => pin.Name == Inputs[i]);
                var source = input?.Recipients.Find(pin => pin.IsOutput && !pin.Item.Removed);
                if (input == null || source == null) continue;

                string setting = names != null && i < names.Length ? names[i] : "";
                int separator = setting.IndexOf('|');
                string label = Clean(separator < 0 ? setting : setting[..separator], 80);
                if (label.Length == 0)
                {
                    string pinName = source.DisplayName?.Value ?? source.Name;
                    label = Clean($"{source.Item.Name} · {pinName}", 80);
                }
                string unit = separator < 0 ? DefaultUnit(source.Name) : Clean(setting[(separator + 1)..], 16);
                // A pin retains its previous sample after rewiring. The current sending pin must
                // have sent the same sample, including when a relay forwarded another item's signal.
                var received = input.LastReceivedSignal;
                var sent = source.LastSentSignal;
                string value = received.CreationTime == sent.CreationTime && received.source == sent.source
                    && received.value == sent.value ? Clean(received.value, 96) : "";
                values.Add(new(label, value.Length == 0 ? "—" : unit.Length == 0 ? value : $"{value} {unit}"));
            }
        }
        return values?.ToArray();
    }

    private static string DefaultUnit(string pinName) => pinName switch
    {
        "charge_%" or "water_%" or "fuel_percentage_left" => "%",
        "power_value_out" or "load_value_out" => "kW",
        _ => ""
    };

    private static string Clean(string? text, int limit)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string visible = text.Length <= limit ? text : text[..(limit - 1)] + "…";
        return visible.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
    }
}
