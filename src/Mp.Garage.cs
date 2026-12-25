using UnityEngine;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Garaje: cada piloto elige coche y librea y marca «listo». Cuando lo están todos los que
    /// están en el garaje, tras una cuenta atrás el anfitrión da la orden y todos cargan el tramo
    /// a la vez. El anfitrión puede salir sin esperar a los que no estén listos.
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>El piloto local ha marcado «listo».</summary>
        internal bool GarageReady;

        const float LaunchDelay = 1.5f; // para que se vea el último «listo» antes de cargar
        float launchAt = -1f;      // (anfitrión) momento de la salida; -1 = sin cuenta atrás

        /// <summary>Segundos que faltan para la salida (solo el anfitrión los conoce con precisión).</summary>
        internal float LaunchCountdown => launchAt < 0f ? -1f : Mathf.Max(0f, launchAt - Time.realtimeSinceStartup);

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

        /// <summary>Anfitrión: cuenta atrás cuando todos los del garaje (al menos 2) están listos.</summary>
        void TickGarage(float now)
        {
            // Fuera del garaje (o ya cargando) no se está «listo».
            if (!InGarage && GarageReady) { GarageReady = false; SendStateNow(); }
            if (!IsHost || !InGarage)
            {
                launchAt = -1f;
                return;
            }
            CountGarage(out int ready, out int total);
            bool all = GarageReady && total >= 2 && ready == total;
            if (!all) { launchAt = -1f; return; }
            if (launchAt < 0f) launchAt = now + LaunchDelay;
            else if (now >= launchAt) HostLaunch();
        }

        /// <summary>Anfitrión: salida ya, con los que estén listos.</summary>
        internal void HostLaunch()
        {
            if (!IsHost || !InGarage || !GarageReady || Plan == null) return;
            launchAt = -1f;
            Broadcast(Packet.Build(Msg.Load, w => w.Write(Plan.RaceId)), true);
            Plugin.Log.LogInfo("Salida al tramo " + Plan.RaceId);
            LoadStageFromGarage();
        }

        void OnLoad(int raceId)
        {
            if (Plan == null || Plan.RaceId != raceId || RaceActive) return;
            if (InGarage && GarageReady) LoadStageFromGarage();
            else if (InGarage) ShowNotice("La carrera ha salido sin ti: no estabas listo.", 8f);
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

        /// <summary>Carga el tramo del plan con el coche elegido (como «empezar» en el garaje del juego).</summary>
        void LoadStageFromGarage()
        {
            if (Plan == null) return;
            EnforcePlan(Plan); // tramo, clima y el texto de clasificación con el coche elegido
            try { CarChooser()?.SetDarkModeBloom(false); } catch { }
            GameModeManager.RallyManager.LoadFirstStage();
        }
    }
}
