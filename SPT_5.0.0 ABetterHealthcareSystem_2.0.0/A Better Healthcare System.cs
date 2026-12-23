using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace ABetterHealthcareSystem
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency("com.sptushonka.core")]
    public sealed class Plugin : BasePlugin
    {
        public const string PluginGuid = "com.zombieghost.abetterhealthcaresystem";
        public const string PluginName = "A Better Healthcare System";
        public const string PluginVersion = "2.0.0";

        internal static ConfigEntry<bool>? EnableMovementDuringSurgery;

        public override void Load()
        {
            EnableMovementDuringSurgery = Config.Bind(
                "General",
                "EnableMovementDuringSurgery",
                true,
                "Allow walking while performing surgery.");

            SurgeryMovementPatch.Install(Log);
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }
    }

    internal static class SurgeryMovementPatch
    {
        private static readonly HashSet<object> ActiveOperations = new HashSet<object>();
        private static readonly Predicate<object> FinishedOperationPredicate = IsOperationFinished;
        private static FieldInfo? _finishedField;
        private static PropertyInfo? _finishedProperty;
        private static ManualLogSource? _logger;

        public static void Install(ManualLogSource logger)
        {
            _logger = logger;

            EnablePatch(new PlayerMoveIgnoredGetterPatch(), logger);
            EnablePatch(new PlayerMoveIgnoredSetterPatch(), logger);
            EnablePatch(new MovementAxesIgnoredGetterPatch(), logger);
            EnablePatch(new MovementAxesIgnoredSetterPatch(), logger);
            EnablePatch(new CanWalkPatch(), logger);
            EnablePatch(new SurgeryStartPatch(), logger);
        }

        private static void EnablePatch(ModulePatch patch, ManualLogSource logger)
        {
            try
            {
                patch.Enable();
                logger.LogInfo($"Enabled {patch.GetType().Name}.");
            }
            catch (Exception exception)
            {
                logger.LogError($"Failed to enable {patch.GetType().Name}: {exception}");
            }
        }

        internal static MethodInfo GetPropertyAccessor(string typeName, string propertyName, bool getter)
        {
            var type = AccessTools.TypeByName(typeName);
            var property = type?.GetProperty(propertyName, AccessTools.all);
            var method = getter ? property?.GetGetMethod(true) : property?.GetSetMethod(true);
            if (method == null)
                throw new MissingMethodException($"{typeName}.{propertyName} {(getter ? "getter" : "setter")}");
            return method;
        }

        internal static MethodInfo GetMovementCapability(string methodName)
        {
            var type = AccessTools.TypeByName("EFT.MovementContext");
            var method = type == null ? null : AccessTools.Method(type, methodName);
            return method ?? throw new MissingMethodException($"EFT.MovementContext.{methodName}");
        }

        internal static MethodInfo GetSurgeryStartMethod()
        {
            var type = AccessTools.TypeByName("EFT.Player+MedsController+MedsInHandsOperation");
            if (type == null)
                throw new TypeLoadException("EFT.Player+MedsController+MedsInHandsOperation");

            var start = FindDeclaredMethod(type, "Start") ?? FindDeclaredMethod(type.BaseType, "Start");
            _finishedField = FindField(type, "_finished");
            _finishedProperty = _finishedField == null ? FindProperty(type, "_finished", "Finished") : null;

            if (start == null)
                throw new MissingMethodException($"{type.FullName}.Start");
            if (_finishedField == null && _finishedProperty == null)
                throw new MissingMemberException($"{type.FullName}._finished or Finished");
            return start;
        }

        private static MethodInfo? FindDeclaredMethod(Type? type, string methodName)
        {
            if (type == null)
                return null;
            return Array.Find(
                type.GetMethods(AccessTools.all),
                method => method.Name == methodName && method.DeclaringType == type);
        }

        private static FieldInfo? FindField(Type? type, string fieldName)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(fieldName, AccessTools.all);
                if (field != null)
                    return field;
            }
            return null;
        }

        private static PropertyInfo? FindProperty(Type? type, params string[] propertyNames)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                foreach (var propertyName in propertyNames)
                {
                    var property = current.GetProperty(propertyName, AccessTools.all);
                    if (property != null)
                        return property;
                }
            }
            return null;
        }

        public static void SurgeryStarted(object? instance)
        {
            if (instance == null)
                return;

            ActiveOperations.Add(instance);
            _logger?.LogInfo("Surgical operation started; walking unlocked.");
        }

        public static bool IsSurgeryActive()
        {
            if (Plugin.EnableMovementDuringSurgery?.Value != true)
                return false;

            ActiveOperations.RemoveWhere(FinishedOperationPredicate);
            return ActiveOperations.Count > 0;
        }

        private static bool IsOperationFinished(object operation)
        {
            if (_finishedField != null)
                return _finishedField.GetValue(operation) is bool finished && finished;
            if (_finishedProperty != null)
                return _finishedProperty.GetValue(operation) is bool propertyFinished && propertyFinished;
            return true;
        }
    }

    internal sealed class PlayerMoveIgnoredGetterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetPropertyAccessor("PlayerCharacterController", "IsMoveIgnored", true);
        }

        [PatchPostfix]
        public static void Postfix(ref bool __result)
        {
            if (SurgeryMovementPatch.IsSurgeryActive())
                __result = false;
        }
    }

    internal sealed class PlayerMoveIgnoredSetterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetPropertyAccessor("PlayerCharacterController", "IsMoveIgnored", false);
        }

        [PatchPrefix]
        public static void Prefix(ref bool value)
        {
            if (SurgeryMovementPatch.IsSurgeryActive())
                value = false;
        }
    }

    internal sealed class MovementAxesIgnoredGetterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetPropertyAccessor("EFT.MovementContext", "IsAxesIgnored", true);
        }

        [PatchPostfix]
        public static void Postfix(ref bool __result)
        {
            if (SurgeryMovementPatch.IsSurgeryActive())
                __result = false;
        }
    }

    internal sealed class MovementAxesIgnoredSetterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetPropertyAccessor("EFT.MovementContext", "IsAxesIgnored", false);
        }

        [PatchPrefix]
        public static void Prefix(ref bool value)
        {
            if (SurgeryMovementPatch.IsSurgeryActive())
                value = false;
        }
    }

    internal sealed class CanWalkPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetMovementCapability("get_CanWalk");
        }

        [PatchPostfix]
        public static void Postfix(ref bool __result)
        {
            if (SurgeryMovementPatch.IsSurgeryActive())
                __result = true;
        }
    }

    internal sealed class SurgeryStartPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SurgeryMovementPatch.GetSurgeryStartMethod();
        }

        [PatchPostfix]
        public static void Postfix(object __instance)
        {
            SurgeryMovementPatch.SurgeryStarted(__instance);
        }
    }
}
