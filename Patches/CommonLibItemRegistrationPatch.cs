using System.Reflection;
using HarmonyLib;
using ProgressiveBotSystem.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;

// ReSharper disable InconsistentNaming

namespace ProgressiveBotSystem.Patches;

[Injectable]
public class CommonLibItemRegistrationPatch : AbstractPatch
{
    private static ModItemOwnershipService _ownership = null!;
    private MethodBase? _targetMethod;

    public CommonLibItemRegistrationPatch(ModItemOwnershipService ownership)
    {
        _ownership = ownership;
    }

    public void EnableIfAvailable()
    {
        if (IsActive)
        {
            return;
        }
        try
        {
            var type = AccessTools.TypeByName("WTTServerCommonLib.Services.WTTCustomItemServiceExtended");
            if (type is null)
            {
                return;
            }

            var method = AccessTools.DeclaredMethod(type, "CreateItemFromConfig");
            var parameters = method?.GetParameters();
            if (
                method is null
                || method.IsStatic
                || method.ReturnType != typeof(bool)
                || parameters is not { Length: 3 }
                || parameters[0].ParameterType != typeof(Assembly)
                || parameters[1].ParameterType != typeof(string)
            )
            {
                throw new MissingMethodException(type.FullName, "CreateItemFromConfig");
            }

            _targetMethod = method;

            Enable();
            _ownership.MarkTrackingAvailable();
        }
        catch (Exception ex)
        {
            if (_targetMethod is not null)
            {
                try
                {
                    new Harmony(HarmonyId).Unpatch(_targetMethod, HarmonyPatchType.All, HarmonyId);
                }
                catch
                {
                    // ignored
                }
            }
            _ownership.ReportTrackingUnavailable(ex);
        }
    }

    protected override MethodBase? GetTargetMethod()
    {
        return _targetMethod;
    }

    [PatchPrefix]
    public static void Prefix(string newItemId, out bool __state)
    {
        __state = _ownership.CanTrackItem(newItemId);
    }

    [PatchFinalizer]
    public static Exception? Finalizer(Assembly assembly, string newItemId, bool __state, Exception? __exception)
    {
        if (__state)
        {
            _ownership.RecordItem(assembly, newItemId);
        }
        return __exception;
    }
}
