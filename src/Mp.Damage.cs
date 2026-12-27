using System;
using HarmonyLib;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Daños del rally por etapas. La contrarreloj, que el multijugador usa por dentro, no tiene
    /// daños: en un rally se aplican con su nivel (el de los ajustes del rally personalizado),
    /// el desgaste se suma al terminar cada tramo y el estado del coche pasa de un tramo al
    /// siguiente (el juego lo guarda en el coche elegido). Las reparaciones, en la parrilla.
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>Nivel de daño (0 ninguno … 4 extremo) en un tramo de rally; null fuera de él.</summary>
        internal int? RallyDamageLevel => InRoom && RaceActive && Plan?.Rally != null ? Mathf.Clamp(Plan.Rally.Damage, 0, 4) : (int?)null;

        /// <summary>
        /// Al cargar una carrera rápida o el primer tramo de un rally, el coche sale como nuevo (si
        /// no, arrastraría los daños del último rally). La suciedad se deja como estaba.
        /// </summary>
        /// <summary>Estado del coche para el registro: «motor 83 %, radiador 100 %…».</summary>
        internal static string CarConditionText()
        {
            var c = GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar?.performancePartsCondition;
            if (c == null) return "unknown";
            string P(float v) => Mathf.RoundToInt(v * 100f) + "%";
            return $"engine {P(c.Engine)}, radiator {P(c.Radiator)}, turbo {P(c.Turbo)}, gearbox {P(c.Transmission)}, "
                + $"aero {P(c.Aerodynamics)}, steering {P(c.Steering)}";
        }

        static void ResetCarCondition()
        {
            try
            {
                var car = GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar;
                if (car == null) return;
                float dirt = car.performancePartsCondition?.Dirtyness ?? 0f;
                car.performancePartsCondition = new Car.PerformancePartsCondition { Dirtyness = dirt };
            }
            catch (Exception e) { Plugin.Log.LogWarning("Could not reset the car condition: " + e.Message); }
        }
    }

    /// <summary>Lo que activa cada nivel de daño, como en el juego (PlayerCollider.Start).</summary>
    [HarmonyPatch(typeof(PlayerCollider), "Start")]
    internal static class RallyDamageLevelPatch
    {
        static void Postfix(PlayerCollider __instance)
        {
            try
            {
                int? level = Mp.I?.RallyDamageLevel;
                if (level == null) return;
                bool performance = level >= 1, terminal = level >= 2, punctures = level >= 2;
                float max = level == 1 ? 0.5f : level == 2 ? 0.7f : level == 3 ? 0.9f : level == 4 ? 1.1f : 0f;
                var t = Traverse.Create(__instance);
                t.Field("isPerformanceDamageEnabled").SetValue(performance);
                t.Field("isTerminalDamageEnabled").SetValue(terminal);
                t.Field("isPuncturesEnabled").SetValue(punctures);
                t.Field("MaxDamage").SetValue(max);
                Plugin.Log.LogInfo("Rally damage level " + level + ". Car at the start: " + Mp.CarConditionText() + ".");
            }
            catch (Exception e) { Plugin.Log.LogError("Rally damage level: " + e); }
        }
    }

    /// <summary>Cada golpe, escalado con el nivel (el juego usa 0,5 en la contrarreloj).</summary>
    [HarmonyPatch(typeof(PerformanceDamageManager), nameof(PerformanceDamageManager.DamageRandomComponent))]
    internal static class RallyHitDamagePatch
    {
        static void Prefix(ref float DamageAmountToAdd)
        {
            int? level = Mp.I?.RallyDamageLevel;
            if (level != null) DamageAmountToAdd *= level.Value / 4f / 0.5f;
        }

        static void Postfix(float DamageAmountToAdd)
        {
            if (Mp.I?.RallyDamageLevel != null)
                Plugin.Log.LogInfo("Rally: hit (" + DamageAmountToAdd.ToString("0.000") + "), car: " + Mp.CarConditionText() + ".");
        }
    }

    /// <summary>El desgaste de cada tramo, con el nivel del rally (lo mismo que hace el juego).</summary>
    [HarmonyPatch(typeof(PerformanceDamageManager), nameof(PerformanceDamageManager.DoWearAndTearStageDamage))]
    internal static class RallyWearPatch
    {
        static readonly float[] Levels = { 0f, 0.3f, 0.5f, 1f, 1.5f };
        static readonly System.Reflection.MethodInfo damage = AccessTools.Method(typeof(PerformanceDamageManager), "DamageComponent");

        static bool Prefix(PerformanceDamageManager __instance)
        {
            int? level = Mp.I?.RallyDamageLevel;
            if (level == null || damage == null) return true;
            try
            {
                float wear = Levels[level.Value];
                if (wear == 0f) return false;
                float distance = (Mathf.Clamp(GameModeManager.GetRallyDataCurrentGameMode().GetCurrentStage().Distance, 3f, 10f) + 10f) / 10f;
                float amount = 0.0125f * wear * wear * distance;
                bool turbo = CarManager.GetCarStatsForCar(GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar).Aspiration
                    != CarSpecs.EngineAspiration.NATURAL;
                foreach (int part in turbo ? new[] { 0, 1, 2, 3 } : new[] { 0, 1, 3 })
                    damage.Invoke(__instance, new object[] { amount, part });
            }
            catch (Exception e) { Plugin.Log.LogError("Rally wear: " + e); }
            return false;
        }
    }

    /// <summary>
    /// Al terminar un tramo del rally: el desgaste, como en el rally del juego (la contrarreloj no
    /// lo suma). Con daño terminal no se suma nada: ya no se corre más.
    /// </summary>
    [HarmonyPatch(typeof(RallyManager), nameof(RallyManager.OnStageOver))]
    internal static class RallyStageOverDamagePatch
    {
        static void Postfix()
        {
            try
            {
                if (Mp.I?.RallyDamageLevel == null || GameModeManager.GameMode != GameModeManager.GAME_MODES.TIME_ATTACK) return;
                var em = GameEntryPoint.EventManager;
                if (em.stageTimerManager.IsTerminalDamaged) { Plugin.Log.LogInfo("Rally: terminal damage."); return; }
                Plugin.Log.LogInfo("Rally: car at the finish: " + Mp.CarConditionText() + ".");
                em.playerManager.performanceDamageManager.DoWearAndTearStageDamage();
                Plugin.Log.LogInfo("Rally: car after the wear: " + Mp.CarConditionText() + ".");
            }
            catch (Exception e) { Plugin.Log.LogError("Rally stage damage: " + e); }
        }
    }
}
