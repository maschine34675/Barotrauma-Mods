using Barotrauma;

namespace Reanimationsserum;

internal static class Recovery
{
    // Revive(true, true) clears wounds, bleeding and oxygen deprivation first.
    // Use recoverable blood loss, not an open wound. Account for other blood loss curves.
    internal static void SetRecoveryHealth(Character target)
    {
        var health = target.CharacterHealth;
        health.RecalculateVitality();
        float budget = health.Vitality - 0.30f * health.MaxVitality;
        if (!(budget > 0)) { return; }
        var loss = health.BloodlossAffliction;
        float low = 0f, high = loss.Prefab.MaxStrength;
        for (int i = 0; i < 14; i++)
        {
            loss.Strength = (low + high) * 0.5f;
            if (loss.GetVitalityDecrease(health) <= budget) { low = loss.Strength; }
            else { high = loss.Strength; }
        }
        loss.Strength = low;
        health.RecalculateVitality();
    }
}
