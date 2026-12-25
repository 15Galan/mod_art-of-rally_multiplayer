using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Garaje: cada piloto elige coche y librea y marca «listo». El primer «listo» pone en marcha una
    /// cuenta atrás; cuando todos están listos o se acaba, todos cargan el tramo a la vez.
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>El piloto local ha marcado «listo».</summary>
        internal bool GarageReady;

        const float CountdownSeconds = 30f; // desde el primer «listo»
        const float LaunchDelay = 1.5f;     // con todos listos, para que se vea el último «listo»
        float countdownEnd = -1f;           // fin de la cuenta atrás; -1 = sin empezar
        float launchAt = -1f;               // (anfitrión) salida anticipada con todos listos

        /// <summary>Segundos que faltan para la salida; -1 si nadie ha marcado «listo».</summary>
        internal float LaunchCountdown => countdownEnd < 0f ? -1f : Mathf.Max(0f, countdownEnd - Time.realtimeSinceStartup);

        internal bool InGarage => LocalPhase == Phase.Garage && Plan != null && !RaceActive;

        internal void SetGarageReady(bool ready)
        {
            if (GarageReady == ready) return;
            GarageReady = ready;
            SendStateNow();
        }

        /// <summary>Pilotos en el garaje para esta carrera y cuántos han marcado «listo».</summary>
        internal void CountGarage(out int ready, out int total)
        {
            ready = total = 0;
            if (Plan == null) return;
            foreach (var m in Members())
            {
                bool inGarage, isReady;
                if (m == Me) { inGarage = InGarage; isReady = GarageReady; }
                else if (Peers.TryGetValue(m.m_SteamID, out var p))
                {
                    inGarage = p.Phase == Phase.Garage && p.RaceId == Plan.RaceId;
                    isReady = p.GarageReady;
                }
                else continue;
                if (!inGarage) continue;
                total++;
                if (isReady) ready++;
            }
        }

        /// <summary>
        /// El primer «listo» pone en marcha la cuenta atrás. La salida llega cuando todos los del
        /// garaje están listos (tras un instante) o cuando se acaba la cuenta atrás; el anfitrión
        /// la anuncia y todos cargan el tramo con el coche que tengan elegido en ese momento.
        /// </summary>
        void TickGarage(float now)
        {
            // Fuera del garaje (o ya cargando) no se está «listo» ni hay cuenta atrás.
            if (!InGarage)
            {
                if (GarageReady) { GarageReady = false; SendStateNow(); }
                countdownEnd = launchAt = -1f;
                return;
            }
            if (!IsHost) return;
            CountGarage(out int ready, out int total);
            if (ready == 0) return;
            if (countdownEnd < 0f)
            {
                countdownEnd = now + CountdownSeconds;
                Broadcast(Packet.Build(Msg.Countdown, w => { w.Write(Plan.RaceId); w.Write(CountdownSeconds); }), true);
            }
            if (ready == total && launchAt < 0f) launchAt = Mathf.Min(countdownEnd, now + LaunchDelay);
            if (now >= countdownEnd || (launchAt >= 0f && now >= launchAt)) HostLaunch();
        }

        void OnCountdown(int raceId, float seconds, float rttToHost)
        {
            if (Plan == null || Plan.RaceId != raceId || !InGarage) return;
            countdownEnd = Time.realtimeSinceStartup + Mathf.Max(0f, seconds - rttToHost * 0.5f);
        }

        /// <summary>Anfitrión: salida al tramo para todos los del garaje.</summary>
        void HostLaunch()
        {
            if (!IsHost || !InGarage || Plan == null) return;
            countdownEnd = launchAt = -1f;
            Broadcast(Packet.Build(Msg.Load, w => w.Write(Plan.RaceId)), true);
            Plugin.Log.LogInfo("Loading stage for race " + Plan.RaceId);
            LoadStageFromGarage();
        }

        void OnLoad(int raceId)
        {
            if (Plan == null || Plan.RaceId != raceId || RaceActive) return;
            if (InGarage) LoadStageFromGarage();
        }

        CarChooserManager carChooser;

        /// <summary>El coche 3D del menú (el del garaje del juego).</summary>
        internal CarChooserManager CarChooser()
        {
            if (carChooser) return carChooser;
            try { if (panels) carChooser = panels.CarChooserManager; } catch { }
            if (!carChooser)
                foreach (var c in Resources.FindObjectsOfTypeAll<CarChooserManager>())
                    if (c.gameObject.scene.IsValid()) { carChooser = c; break; }
            return carChooser;
        }

        /// <summary>Si la cuenta atrás acaba con un coche bloqueado elegido, se usa el primero desbloqueado.</summary>
        void EnsureUnlockedCar()
        {
            var season = GameModeManager.GetSeasonDataCurrentGameMode();
            if (season?.SelectedCar?.carStats == null || season.SelectedCar.carStats.IsUnlocked) return;
            var cars = CarManager.GetCurrentCarsListForClass((Car.CarClass)Plan.CarClass);
            int i = cars == null ? -1 : cars.FindIndex(c => c.carStats != null && c.carStats.IsUnlocked);
            if (i < 0) return;
            CarManager.SetChosenCar(i);
            var liveries = LiveryManager.GetValidLiveries(cars[i].prefabName);
            if (liveries != null && liveries.Length > 0) CarManager.SetChosenLivery(liveries[0]);
        }

        /// <summary>Carga el tramo del plan con el coche elegido (como «empezar» en el garaje del juego).</summary>
        void LoadStageFromGarage()
        {
            if (Plan == null) return;
            EnsureUnlockedCar();
            EnforcePlan(Plan); // tramo, clima y el texto de clasificación con el coche elegido
            try { CarChooser()?.SetDarkModeBloom(false); } catch { }
            GameModeManager.RallyManager.LoadFirstStage();
        }
    }
}
