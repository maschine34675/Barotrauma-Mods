using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Plugins;

namespace Schwarmtorpedos;

public sealed class Plugin : IBarotraumaPlugin
{
    private readonly List<(XAttribute attribute, string original, string applied)> changes = new();

    public void Init() { }

    public void OnContentLoaded()
    {
        Restore();
        Tune("swarmtorpedo_explosive", 12, 300);
        Tune("swarmtorpedo_antiarmor", 12, 300);
        Tune("swarmtorpedo_incendiary", 12, 300);
        Tune("swarmtorpedo_advanced", 50, 600);
    }

    private void Tune(string id, int acceleration, int trackingSpeed)
    {
        // Item components are constructed from this in-memory XML when a round is spawned.
        if (!ItemPrefab.Prefabs.TryGet(id, out var prefab) ||
            prefab?.ConfigElement?.GetChildElement("PropelledProjectile") is not { } projectile)
            return;

        if (!Boost(projectile, "maxspeed", 10)) return;
        foreach (var effect in projectile.GetChildElements("StatusEffect"))
        {
            // Leave ejection and motor shutdown alone.
            if (effect.GetAttributeString("type", "") == "OnUse" && effect.GetAttributeFloat("delay", 0f) == 0.5f)
            {
                Boost(effect, "acceleration", acceleration);
                Boost(effect, "trackingspeed", trackingSpeed);
            }
        }
    }

    private bool Boost(ContentXElement element, string key, int baseline)
    {
        // Only change stock values. Do not compound another mod's tuning on reload.
        if (element.GetAttributeFloat(key, -1f) != baseline || element.GetAttribute(key) is not { } attribute)
            return false;
        string value = XmlConvert.ToString(baseline * 1.5f);
        changes.Add((attribute, attribute.Value, value));
        attribute.Value = value;
        return true;
    }

    private void Restore()
    {
        foreach (var (attribute, original, applied) in changes)
        {
            if (attribute.Value == applied) attribute.Value = original;
        }
        changes.Clear();
    }

    public void Dispose() => Restore();
}
