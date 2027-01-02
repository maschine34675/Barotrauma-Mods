using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using System.Collections;
using System.Reflection;
using System.Xml.Linq;


namespace Modulwerft;

public sealed class Plugin : IBarotraumaPlugin
{
    internal static IDebugConsole? Log;
    private static Harmony? harmony;
    private static bool bound;
    private static string boundAt = "";
    private ISimpleHookService? hooks;
    private static Assembly? connected;
    internal static string LastError = "";
    private static readonly HashSet<string> warnings = new();
    public void Init()
    {
        Log = PluginServiceProvider.GetService<IDebugConsole>();
        harmony = PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony();
        Log.RegisterCommand("outpostshipyard|modulwerft", "Shows the version, module layout, last input and errors. Use outpostshipyard diagnostics for details.",
            CommandFlags.DoNotRelayToServer, Status);
        // A package can finish before Home & Harbor is even registered.
        // On a later round the DLC may also have been reloaded via the mods menu.
        hooks = PluginServiceProvider.GetService<ISimpleHookService>();
        hooks.RegisterHook<PluginRoundStartedDelegate>(RoundStarted);
        Bind("Plugin startup");
    }

    public void OnContentLoaded()
    {
        // This is the per-package callback. Wait for the game-wide callback
        // before retrying. It runs immediately if content is already loaded.
        GameMain.ExecuteAfterContentFinishedLoading(ContentReady);
    }
    private static void ContentReady() => Bind("Content loaded");
    private static void RoundStarted(GameSession _) => Bind("Round start");

    private static void Status(string[] args)
    {
        Bind("Console command");
        try
        {
            foreach (string line in Diagnostics(args.Any(x => x.Equals("diagnostics", StringComparison.OrdinalIgnoreCase)
                || x.Equals("diagnose", StringComparison.OrdinalIgnoreCase))))
                Log?.NewMessage(line);
        }
        catch (Exception ex) { Warn("Diagnostics",ex); }
    }

    internal static string[] Diagnostics(bool full)
    {
        var lines = new List<string>
        {
            $"Outpost Shipyard {typeof(Plugin).Assembly.GetName().Version?.ToString(3)} · {(GameMain.IsSingleplayer ? "Single-player / local" : "Multiplayer (inactive)")} · " +
            (bound ? $"Home & Harbor {connected?.GetName().Version} connected" : "Home & Harbor disconnected"),
            PlanPanel.Describe()
        };
        if (full && bound) lines.Add($"Connected at · {boundAt}");
        if (!PlanPanel.Puzzling)
        {
            lines.Add(Controls.Describe());
            if (full || PlanPanel.Updates > 0) lines.Add(Controls.LastAction);
            if (full) lines.Add(Controls.Details());
        }
        else lines.Add("Draft open. Select “Apply layout” to queue your changes.");
        if (LastError.Length!=0) lines.Add("Last error · " + LastError);
        else if (full) lines.Add("No exceptions recorded.");
        if (!full) lines.Add(PlanPanel.Puzzling ? "Use outpostshipyard diagnostics for details." :
            "Select “Puzzle mode” at the top of the “Modules” tab. Use outpostshipyard diagnostics for details.");
        return lines.ToArray();
    }
    internal static void Warn(string stage, Exception ex)
    {
        ex = ex.GetBaseException();
        LastError = $"{stage} · {ex.GetType().Name} · {ex.Message}";
        if (warnings.Add(stage)) Log?.AddWarning(LastError);
    }

    // Disabled or reloaded DLC assemblies can remain in the process. Prefer
    // the instance actually registered by the game's plugin loader.
    private static Assembly? ActiveDlc()
    {
        var game = typeof(GameMain).Assembly;
        var loader = game.GetType("Barotrauma.Plugins.PluginLoader");
        if (loader?.GetProperty("LoadedPlugins",Bridge.Any)?.GetValue(null) is IEnumerable live)
        {
            foreach (var plugin in live)
            {
                var type = plugin.GetType();
                var asm = type.GetProperty("Assembly",Bridge.Any)?.GetValue(plugin)
                    ?? type.GetField("Assembly",Bridge.Any)?.GetValue(plugin);
                if (asm is Assembly a && a.GetName().Name=="HomeAndHarborClient") return a;
            }
            return null;
        }
        return AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name=="HomeAndHarborClient");
    }

    private static void Bind(string reason)
    {
        if (harmony == null) return;
        try
        {
            var dlc = ActiveDlc();
            if (bound && connected == dlc) return;
            if (bound)
            {
                PlanPanel.RemoveAll();
                harmony.UnpatchSelf();
                Workspace.Reset();
                bound = false;
                boundAt = "";
                connected = null;
            }
            if (dlc == null) return;
            var ui = dlc.GetType("HomeAndHarbor.OutpostBuilderUI", true)!;
            var builder = dlc.GetType("HomeAndHarbor.OutpostBuilder", true)!;
            var data = dlc.GetType("HomeAndHarbor.PersistentOutpostData", true)!;
            Bridge.Bind(ui, builder, data);
            void Hook(Type type, string name, string handler)
            {
                var target = type.GetMethod(name, Bridge.Any) ?? throw new MissingMethodException(type.Name, name);
                harmony!.Patch(target, postfix: new HarmonyMethod(typeof(Plugin), handler));
            }
            Hook(ui, "CreateUI", nameof(Created));
            Hook(ui, "UpdateMiniMap", nameof(EnsurePanel));
            Hook(builder, "HasOutpostModulesReadyToBuildOrRemove", nameof(Ready));
            Hook(builder, "HallwayNeedsRebuild", nameof(Rebuild));
            Hook(builder, "LoadOutpostEntities", nameof(Loaded));
            Hook(data, "SaveCurrentOutpost", nameof(Saved));
            BuildMenu.Bind(harmony, ui, builder);
            connected = dlc;
            boundAt = reason;
            bound = true;
        }
        catch (Exception ex) { harmony.UnpatchSelf(); Warn("DLC connection", ex); }
    }

    private static void Created(object __instance)
    {
        if (!GameMain.IsSingleplayer) return;
        try { PlanPanel.Attach(__instance, Bridge.Read(__instance,"miniMapContainer") as GUICustomComponent); }
        catch (Exception ex) { Warn("Module layout integration",ex); }
    }
    private static void EnsurePanel(object __instance, GUICustomComponent __1)
    {
        // Also covers activation with the module tab already constructed.
        if (!GameMain.IsSingleplayer) return;
        try { PlanPanel.Attach(__instance,__1); }
        catch (Exception ex) { Warn("Module layout integration",ex); }
    }
    private static void Ready(ref bool __result)
    {
        if (__result || !GameMain.IsSingleplayer || !Workspace.Pending) return;
        try
        {
            if (Workspace.Outpost == Level.Loaded?.StartOutpost && Level.IsLoadedOutpost && Workspace.Data != null &&
                Bridge.Owned(Workspace.Data) && !Bridge.Busy(Workspace.Data)) __result = true;
        }
        catch (Exception ex) { Warn("Reload option", ex); }
    }
    private static void Rebuild(PlacedModule __0, ref bool __result)
    {
        // Even a reattachment with identical final coordinates needs a new passage.
        if (!__result && GameMain.IsSingleplayer && Workspace.Rewired(__0)) __result = true;
    }
    private static void Saved(Submarine __0, XElement ___OutpostEntitiesElement)
    {
        if (Workspace.Outpost != __0 || __0.OutpostModules.Any(m => m.TemporaryMoveOffset != Microsoft.Xna.Framework.Vector2.Zero))
            return;
        try
        {
            if (GameMain.IsSingleplayer && Workspace.Pending)
                Connections.Save(__0, ___OutpostEntitiesElement);
        }
        catch (Exception ex) { Warn("Saving module connections", ex); }
        finally { Workspace.Reset(); }
    }

    // The generator has picked the surviving doors. MapLoaded has not yet
    // applied the serialized disabled flags to their physics bodies.
    private static void Loaded(Submarine __0, object __1, bool __3)
    {
        if (__3 || !GameMain.IsSingleplayer) return; // entrance-only preview
        try
        {
            if (Bridge.IsOwn(__1)) Connections.Restore(__0);
        }
        catch (Exception ex) { Warn("Restoring module connections", ex); }
    }
    public void Dispose()
    {
        hooks?.DeregisterHook<PluginRoundStartedDelegate>(RoundStarted);
        hooks = null;
        boundAt = "";
        PlanPanel.RemoveAll();
        Workspace.Reset();
        Controls.ClearDiagnostics();
        LastError = "";
        connected = null;
        bound = false;
        harmony = null;
        Log?.DeregisterCommand("outpostshipyard");
        Log = null;
        warnings.Clear();
    }
}

internal static class Bridge
{
    internal const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Dictionary<string, FieldInfo> fields = new();
    private static MethodInfo refresh = null!, canManage = null!, restricted = null!, findPrefab = null!;
    private static PropertyInfo owned = null!, building = null!, removing = null!;
    internal static void Bind(Type ui, Type builder, Type data)
    {
        fields.Clear();
        foreach (var n in new[]{"outpost","outpostData","selectedModule","movingModule","movingPendingModule",
            "miniMapContainer","selectedModulePrefab"})
            fields.Add(n, ui.GetField(n, Any) ?? throw new MissingFieldException(n));
        refresh = ui.GetMethod("RecreateMiniMap", Any) ?? throw new MissingMethodException();
        canManage = builder.GetMethod("AllowedToManageOutpost", Any) ?? throw new MissingMethodException();
        restricted = builder.GetMethod("ModuleAboveRestrictedModule", Any) ?? throw new MissingMethodException();
        findPrefab = builder.GetMethod("FindModulePrefab", Any) ?? throw new MissingMethodException();
        owned = data.GetProperty("IsPlayerOwned", Any) ?? throw new MissingMemberException();
        building = data.GetProperty("PendingOutpostModules", Any) ?? throw new MissingMemberException();
        removing = data.GetProperty("PendingModuleRemovals", Any) ?? throw new MissingMemberException();
    }
    internal static object? Read(object ui, string id) => fields[id].GetValue(ui);
    internal static bool IsOwn(object data) => (bool)owned.GetValue(data)!;
    internal static bool CanManage() => (bool)canManage.Invoke(null,null)!;
    internal static bool Owned(object data) => IsOwn(data) && CanManage();
    internal static bool Busy(object data) => ((IEnumerable)building.GetValue(data)!).Cast<object>().Any()
        || ((IEnumerable)removing.GetValue(data)!).Cast<object>().Any();
    internal static bool Restricted(PlacedModule m, IEnumerable<PlacedModule> others) =>
        (bool)restricted.Invoke(null, [m,others])!;
    internal static bool NoBuildingAbove(PlacedModule m)
    {
        var prefab = findPrefab.Invoke(null,[m]);
        return prefab?.GetType().GetProperty("DisallowModulesAbove",Any)?.GetValue(prefab) is true;
    }
    internal static void Refresh(object ui) => refresh.Invoke(ui,null);
}
