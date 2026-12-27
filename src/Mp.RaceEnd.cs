using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Cierre de la carrera: cuando llega el primero, el anfitrión pone en marcha una cuenta atrás
    /// de 60 segundos; cuando han terminado todos o se agota, la carrera se cierra y a quien siga
    /// en el tramo se le da por no terminado.
    /// </summary>
    public sealed partial class Mp
    {
        const float FinishWindow = 60f;
        float raceEndAt = -1f;      // fin de la cuenta atrás (-1 = nadie ha llegado aún)
        internal bool RaceOver;     // la carrera se ha cerrado
        /// <summary>Título del final en lugar de «daño terminal» cuando el mod cierra tu tramo (ver EndTitlePatch).</summary>
        internal string EndTitle;
        int raceOverSentFor;        // (anfitrión) carrera ya cerrada

        /// <summary>Segundos que quedan para el cierre; -1 si no hay cuenta atrás.</summary>
        internal float RaceEndCountdown => raceEndAt < 0f || RaceOver ? -1f : Mathf.Max(0f, raceEndAt - Time.realtimeSinceStartup);

        void ResetRaceEnd()
        {
            raceEndAt = -1f;
            RaceOver = false;
        }

        /// <summary>Anfitrión: cuenta atrás al llegar el primero y cierre con todos o al agotarse.</summary>
        void TickRaceEnd(float now)
        {
            if (!InMpStage || RaceOver) return;
            if (!IsHost)
            {
                // Por si el anfitrión desaparece: se cierra igualmente poco después de su cuenta atrás.
                if (raceEndAt > 0f && now >= raceEndAt + 5f) OnRaceOver(Plan.RaceId);
                return;
            }
            if (raceOverSentFor == Plan.RaceId) return;
            bool anyFinished = false, allDone = true;
            int count = 0;
            foreach (var id in Participants())
            {
                if (!IsComing(id)) continue;
                count++;
                var ph = PhaseOf(id);
                if (ph == Phase.Finished) anyFinished = true;
                if (ph < Phase.Finished) allDone = false;
            }
            if (count == 0) return;
            if (anyFinished && raceEndAt < 0f)
            {
                raceEndAt = now + FinishWindow;
                Broadcast(Packet.Build(Msg.RaceEnd, w => { w.Write(Plan.RaceId); w.Write(FinishWindow); }), true);
                Plugin.Log.LogInfo("First driver finished: the race closes in " + FinishWindow + " s.");
            }
            if (allDone || (raceEndAt > 0f && now >= raceEndAt))
            {
                raceOverSentFor = Plan.RaceId;
                if (Plan.Rally != null) CollectTimedOut(); // antes de que se les cierre el tramo
                Broadcast(Packet.Build(Msg.RaceOver, w => w.Write(Plan.RaceId)), true);
                Plugin.Log.LogInfo(allDone ? "Everyone finished: race closed." : "Countdown over: race closed.");
                OnRaceOver(Plan.RaceId);
                if (Plan.Rally != null) HostCloseRallyStage(now);
            }
        }

        CarController parkedCar;
        Drivetrain parkedDrivetrain;
        Wheel[] parkedWheels;
        SoundController parkedSound;

        /// <summary>
        /// Tras la meta (sin la repetición del juego) tu coche queda congelado, pero el motor seguiría
        /// empujando las ruedas, que patinarían contra el suelo: punto muerto, frenos y ruedas quietas.
        /// Sus sonidos se quedan en pausa (lo hace el juego en ese estado), pero el controlador de sonido
        /// del coche los volvería a lanzar en cada paso de física: se apaga mientras está aparcado.
        /// </summary>
        void TickParked()
        {
            var em = ExistingEventManager();
            if (!InMpStage || LocalPhase < Phase.Finished || em == null || em.status != EventStatusEnums.EventStatus.FINISHED) return;
            var car = em.playerManager?.PlayerObject;
            if (!car) return;
            if (!parkedCar || parkedCar.gameObject != car)
            {
                parkedCar = car.GetComponent<CarController>();
                parkedDrivetrain = car.GetComponent<Drivetrain>();
                parkedWheels = car.GetComponentsInChildren<Wheel>();
                parkedSound = car.GetComponentInChildren<SoundController>();
                Plugin.Log.LogInfo("Car parked after the finish.");
            }
            if (parkedSound && parkedSound.enabled) parkedSound.enabled = false;
            if (parkedCar)
            {
                parkedCar.throttleInput = 0f;
                parkedCar.brakeInput = 1f;
                parkedCar.handbrakeInput = 1f;
            }
            if (parkedDrivetrain)
            {
                parkedDrivetrain.throttle = 0f;
                parkedDrivetrain.gear = parkedDrivetrain.neutral;
            }
            foreach (var w in parkedWheels)
            {
                if (!w) continue;
                w.angularVelocity = 0f;
                w.brake = 1f;
                w.handbrake = 1f;
            }
        }

        void OnRaceEnd(int raceId, float seconds, float rttToHost)
        {
            if (Plan == null || Plan.RaceId != raceId || RaceOver) return;
            raceEndAt = Time.realtimeSinceStartup + Mathf.Max(0f, seconds - rttToHost * 0.5f);
        }

        /// <summary>La carrera se ha cerrado: quien siga en el tramo termina sin tiempo.</summary>
        void OnRaceOver(int raceId)
        {
            if (Plan == null || Plan.RaceId != raceId || RaceOver) return;
            RaceOver = true;
            if (!InMpStage || LocalPhase >= Phase.Finished) return;
            Plugin.Log.LogInfo("Race closed before you finished.");
            var em = ExistingEventManager();
            try
            {
                if (em != null && em.status == EventStatusEnums.EventStatus.UNDERWAY)
                {
                    if (MpPaused) SetMpPaused(false, null);
                    EndTitle = "fuera de tiempo";
                    em.OnEventOver(true); // como un daño terminal: el juego cierra el tramo
                }
            }
            catch (System.Exception e) { Plugin.Log.LogError("Race close: " + e); }
            OnLocalFinished(true);
        }
    }
}
