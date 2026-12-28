using Barotrauma;

namespace Crewmonitor;

internal enum Severity { Stable, Warning, Critical }

internal sealed record Vitals(string Name, string Room, int Percent, Severity Severity, bool RapidLoss,
    string Summary, string Details)
{
    public bool Bleeding { get; init; }
    public bool OxygenLow { get; init; }
    public bool Poisoned { get; init; }
    public bool Unconscious { get; init; }
}

internal sealed class CrewVitals
{
    private readonly Queue<(double Time, float Vitality, float Oxygen)> recent = new();
    private double lastSample = double.NegativeInfinity;
    private Severity oxygenLevel, vitalityLevel;

    public Vitals Sample(Character character, double now)
    {
        var health = character.CharacterHealth;
        float poisonFraction = 0;
        var injuries = new List<(float Strength, string Label)>();
        foreach (var affliction in health.GetAllAfflictions())
        {
            var prefab = affliction.Prefab;
            float strength = affliction.Strength;
            if (prefab.IsBuff || strength <= 0 || strength < prefab.ActivationThreshold) continue;
            if (prefab.AfflictionType == AfflictionPrefab.PoisonType && prefab.MaxStrength > 0)
                poisonFraction = Math.Max(poisonFraction, strength / prefab.MaxStrength);

            if (prefab.AfflictionType != AfflictionPrefab.DamageType && prefab.AfflictionType != AfflictionPrefab.BurnType)
                continue;
            if (strength < Math.Max(2, prefab.ShowInHealthScannerThreshold)) continue;
            string label = prefab.Name.Value;
            var limb = health.GetAfflictionLimb(affliction);
            if (limb != null)
            {
                var location = TextManager.Get("healthlimbname." + limb.type);
                if (location.Loaded && !string.IsNullOrWhiteSpace(location.Value)) label += " (" + location.Value + ")";
            }
            if (!string.IsNullOrWhiteSpace(label)) injuries.Add((strength, label));
        }
        string injuryDetails = string.Join(", ", injuries.OrderByDescending(x => x.Strength)
            .Select(x => x.Label).Distinct().Take(3));
        var hull = character.CurrentHull;
        string room = hull == null ? "Outside" : hull.DisplayName?.Value ?? "";
        if (string.IsNullOrWhiteSpace(room)) room = "Unnamed room";
        return Evaluate(character.Info?.Name ?? character.Name, room, health.HealthPercentage, health.OxygenAmount,
            character.Bleeding, health.BloodlossAffliction?.Strength ?? 0, poisonFraction, character.IsUnconscious,
            injuryDetails, now);
    }

    internal Vitals Evaluate(string name, string room, float vitality, float oxygen, float bleeding, float bloodLoss,
        float poisonFraction, bool unconscious, string injuries, double now)
    {
        if (now < lastSample || now - lastSample > 5)
        {
            recent.Clear();
            vitalityLevel = oxygenLevel = Severity.Stable;
            lastSample = double.NegativeInfinity;
        }
        while (recent.Count > 0 && now - recent.Peek().Time > 5) recent.Dequeue();
        float vitalityDrop = 0, oxygenDrop = 0;
        foreach (var previous in recent)
        {
            vitalityDrop = Math.Max(vitalityDrop, previous.Vitality - vitality);
            oxygenDrop = Math.Max(oxygenDrop, previous.Oxygen - oxygen);
        }
        if (now - lastSample >= 0.1)
        {
            recent.Enqueue((now, vitality, oxygen));
            lastSample = now;
        }
        bool rapidVitality = vitalityDrop >= 10;
        bool rapidOxygen = oxygenDrop >= 15;
        // Use a wider recovery threshold so the alarm stays quiet near a boundary.
        oxygenLevel = LowValueLevel(oxygen, 75, CharacterHealth.InsufficientOxygenThreshold, oxygenLevel);
        vitalityLevel = LowValueLevel(vitality, 80, 35, vitalityLevel);
        bool isBleeding = bleeding >= 1;
        bool poisoned = poisonFraction > 0;
        bool oxygenLow = oxygenLevel != Severity.Stable || rapidOxygen;
        var severity = Severity.Stable;
        string summary = "Stable";
        void Flag(Severity level, string reason)
        {
            if (level <= severity) return;
            severity = level;
            summary = reason;
        }
        if (unconscious) Flag(Severity.Critical, "Unconscious");
        Flag(oxygenLevel, "Low oxygen");
        if (isBleeding) Flag(bleeding >= 20 ? Severity.Critical : Severity.Warning, "Bleeding");
        if (bloodLoss >= 10) Flag(bloodLoss >= 35 ? Severity.Critical : Severity.Warning, "Blood loss");
        if (poisoned) Flag(poisonFraction >= 0.4f ? Severity.Critical : Severity.Warning, "Poisoning");
        if (rapidOxygen) Flag(Severity.Warning, "O₂ falling fast");
        if (rapidVitality) Flag(Severity.Warning, "Vitality falling fast");
        Flag(vitalityLevel, vitalityLevel == Severity.Critical ? "Critical vitality" : "Low vitality");
        if (injuries.Length != 0) Flag(Severity.Warning, "Injured");

        var details = new List<string>();
        if (unconscious) details.Add("Unconscious");
        if (oxygenLow) details.Add($"O₂ {Percent(oxygen)}%");
        if (rapidOxygen) details.Add($"O₂ down {MathF.Round(oxygenDrop):0} points");
        if (isBleeding) details.Add(bleeding >= 20 ? "Heavy bleeding" : "Active bleeding");
        if (bloodLoss >= 10) details.Add(bloodLoss >= 35 ? "Severe blood loss" : "Blood loss");
        if (poisoned) details.Add("Poisoning");
        if (rapidVitality) details.Add($"Vitality down {MathF.Round(vitalityDrop):0} points");
        if (injuries.Length != 0) details.Add(injuries);
        return new Vitals(name, room, Percent(vitality), severity, rapidVitality || rapidOxygen,
            summary, string.Join(" · ", details))
        {
            Bleeding = isBleeding, OxygenLow = oxygenLow, Poisoned = poisoned, Unconscious = unconscious
        };
    }

    private static int Percent(float value) => (int)MathF.Round(Math.Clamp(value, 0, 100));

    private static Severity LowValueLevel(float value, float warning, float critical, Severity previous)
    {
        if (value <= critical || previous == Severity.Critical && value < critical + 5) return Severity.Critical;
        if (value <= warning || previous != Severity.Stable && value < warning + 5) return Severity.Warning;
        return Severity.Stable;
    }
}
