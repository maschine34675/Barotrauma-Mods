using Barotrauma;
using HarmonyLib;
using System.Reflection;
using System.Reflection.Emit;
using Side = Barotrauma.OutpostModuleInfo.GapPosition;

namespace Modulwerft;

// Until the reload the physical passage still belongs to the old layout.
// Only the DLC placement code should see the queued connections.
internal static class BuildMenu
{
    internal static void Bind(Harmony harmony, Type ui, Type builder)
    {
        void Patch(Type type, string name)
        {
            var target = type.GetMethod(name, Bridge.Any) ?? throw new MissingMethodException(type.Name, name);
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(BuildMenu), nameof(UsePlan)));
        }
        Patch(ui, "CreateMiniMap");
        Patch(ui, "UpdatePlacingNewModule");
        Patch(ui, "DrawPendingModuleHallway");
        Patch(builder, "TryPlaceModule");
    }

    private static IEnumerable<CodeInstruction> UsePlan(IEnumerable<CodeInstruction> instructions)
    {
        var disabled = AccessTools.PropertyGetter(typeof(MapEntity), nameof(MapEntity.IsDisabled));
        var direction = AccessTools.Method(typeof(OutpostGenerator), nameof(OutpostGenerator.GetGapPosition), [typeof(Gap)]);
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(disabled))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(BuildMenu), nameof(Available));
            }
            else if (instruction.Calls(direction))
                instruction.operand = AccessTools.Method(typeof(BuildMenu), nameof(Direction));
            yield return instruction;
        }
    }

    private static bool Editing(Gap gap) => Workspace.Pending && GameMain.IsSingleplayer &&
        Workspace.Outpost == gap.Submarine && Layout.Real(gap);

    internal static bool Available(MapEntity entity)
    {
        if (entity is not Gap gap || !Editing(gap)) return entity.IsDisabled;
        return !Workspace.Occupied(gap) && (gap.IsDisabled || Workspace.OldSide(gap) != Side.None);
    }

    internal static Side Direction(Gap gap)
    {
        if (Editing(gap) && !Workspace.Occupied(gap))
        {
            var side = Workspace.OldSide(gap);
            if (side != Side.None) return side;
        }
        return OutpostGenerator.GetGapPosition(gap);
    }
}
