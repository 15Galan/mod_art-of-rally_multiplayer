using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Pilotos de prueba: participantes simulados por el anfitrión, para probar la sala,
    /// la parrilla, las libreas, el panel de carrera y la clasificación sin nadie más.
    /// No pasan por la red: se comportan como un Peer que "envía" estado e instantáneas.
    /// Se activan con [Pruebas] PilotosDePrueba = true en el .cfg del mod.
    /// </summary>
    public sealed partial class Mp
    {
        sealed class Bot
        {
            public int Index;
            public int RaceId;           // carrera para la que se preparó
            public float ReadyAt;        // momento en que pulsa "empezar"
            public float GarageReadyAt;  // momento en que marca «listo» en el garaje
            public bool OnGrid;
            public Vector3 GridPos;
            public float GridDistance;
            public float Lateral, Lane;  // desplazamiento lateral inicial y carril de crucero
            public float Distance, Speed, MaxSpeed;
            public float StartedAt = -1f;
            public float DnfAt = -1f;    // progreso al que abandona (-1 = nunca)
            public float NextSnap;
            public Quaternion Rot;
            public bool Braking;          // reduciendo (luces de freno)
            public float PushOffset, PushVel; // desplazamiento lateral por un golpe (m, m/s)
        }

        readonly Dictionary<ulong, Bot> bots = new Dictionary<ulong, Bot>();
        float carHeight; bool gridKnown; // altura del coche sobre el suelo (la del coche local)

        static readonly string[] BotNames =
        {
            "Piloto de prueba 1",
            "Piloto de prueba 2",
            "Piloto de prueba 3 con un nombre larguísimo para probar los textos",
            "Piloto de prueba 4",
            "Piloto de prueba 5",
        };

        internal bool BotsAllowed => Plugin.TestDrivers.Value && IsHost;
        internal int BotCount => bots.Count;
        internal bool IsBot(CSteamID id) => bots.ContainsKey(id.m_SteamID);

        internal void AddBot()
        {
            if (!BotsAllowed || Members().Count >= MaxPlayers) return;
            int index = 0;
            while (bots.ContainsKey(BotId(index).m_SteamID)) index++;
            var id = BotId(index);
            bots[id.m_SteamID] = new Bot { Index = index };
            Peers[id.m_SteamID] = new Peer { Id = id, Name = BotNames[index % BotNames.Length], LastSeen = Time.realtimeSinceStartup };
            Plugin.Log.LogInfo("Test driver added: " + Peers[id.m_SteamID].Name);
        }

        internal bool RemoveBot(CSteamID id)
        {
            if (!bots.Remove(id.m_SteamID)) return false;
            if (Peers.TryGetValue(id.m_SteamID, out var p)) p.Car?.Destroy();
            Peers.Remove(id.m_SteamID);
            return true;
        }

        void ClearBots()
        {
            foreach (var id in new List<ulong>(bots.Keys)) RemoveBot(new CSteamID(id));
        }

        /// <summary>ID ficticio (cuenta individual válida que no existe en Steam).</summary>
        static CSteamID BotId(int index) =>
            new CSteamID(new AccountID_t(0x7FFFFF00u + (uint)index), EUniverse.k_EUniversePublic, EAccountType.k_EAccountTypeIndividual);

        void TickBots(float now)
        {
            if (bots.Count == 0) return;
            if (!IsHost) { ClearBots(); return; }
            foreach (var kv in bots)
            {
                var p = Peers[kv.Key];
                var b = kv.Value;
                p.LastSeen = now;
                p.Version = Plugin.ProtocolVersion;
                if (!RaceActive) TickBotMenu(p, b);
                else TickBotRace(p, b, now);
            }
        }

        void TickBotMenu(Peer p, Bot b)
        {
            b.OnGrid = false;
            b.StartedAt = -1f;
            gridKnown = false;
            if (Plan == null)
            {
                p.RaceId = 0;
                p.Phase = HostSettingUp ? Phase.Setup : Phase.Menu;
                p.GarageReady = false;
                p.FinishMs = -1;
                return;
            }
            if (b.RaceId != Plan.RaceId)
            {
                b.RaceId = Plan.RaceId;
                b.GarageReadyAt = Time.realtimeSinceStartup + Random.Range(1.5f, 5f);
                PickCar(p, (Car.CarClass)Plan.CarClass);
            }
            p.RaceId = Plan.RaceId;
            p.Phase = Phase.Garage;
            p.GarageReady = Time.realtimeSinceStartup >= b.GarageReadyAt;
            p.FinishMs = -1;
        }

        static void PickCar(Peer p, Car.CarClass cls)
        {
            p.CarPrefab = "Car_Mini"; p.LiveryName = ""; p.LiveryPath = ""; p.LiveryType = 0;
            try
            {
                var cars = CarManager.GetCurrentCarsListForClass(cls);
                if (cars == null || cars.Count == 0) return;
                var car = cars[Random.Range(0, cars.Count)];
                p.CarPrefab = car.prefabName;
                var liveries = LiveryManager.GetValidLiveries(car.prefabName, true);
                if (liveries != null && liveries.Length > 0)
                {
                    var l = liveries[Random.Range(0, liveries.Length)];
                    p.LiveryName = l.Name ?? "";
                    p.LiveryPath = l.TexturePath ?? "";
                    p.LiveryType = (int)l.Type;
                }
                Plugin.Log.LogInfo($"{p.Name}: car {p.CarPrefab}, livery '{p.LiveryName}'.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Test driver without a car: " + e.Message); }
        }

        void TickBotRace(Peer p, Bot b, float now)
        {
            if (Plan == null || !Plan.Grid.Contains(p.Id.m_SteamID)) { p.Phase = Phase.Menu; return; }
            p.RaceId = Plan.RaceId;
            if (p.Phase == Phase.Finished || p.Phase == Phase.Dnf) { SendBotSnap(p, b, now, 0f); return; }
            if (RaceOver && p.Phase == Phase.Racing)
            {
                // Como un jugador real: con la carrera cerrada, queda sin terminar.
                p.Phase = Phase.Dnf;
                p.FinishMs = -1;
                b.Speed = 0f;
                Plugin.Log.LogInfo(p.Name + " is out of time (test).");
                return;
            }

            var em = ExistingEventManager() as StageSceneManager;
            var pm = em?.playerManager;
            if (LocalPhase < Phase.PreStage || pm == null || !pm.PlayerObject || !Track.HasPath)
            {
                p.Phase = Phase.Loading;
                return;
            }

            // Altura del coche sobre el suelo: la del coche local mientras sigue parado en su casilla.
            if (!gridKnown && LocalPhase <= Phase.Ready)
            {
                var car = pm.PlayerObject.transform;
                float g = GroundY(car.position, car.position.y - 0.5f);
                carHeight = float.IsNaN(g) ? 0.5f : Mathf.Clamp(car.position.y - g, 0f, 1.5f);
                gridKnown = true;
            }
            if (!gridKnown) { p.Phase = Phase.Loading; return; }

            if (!b.OnGrid)
            {
                // La misma casilla que calcularía ese piloto en su juego.
                int slot = Plan.SlotOf(p.Id.m_SteamID);
                if (!Grid.Pose(slot, Plan.Grid.Count, Plan.Forward, pm.PlayerObject.transform, out Vector3 ground, out Quaternion gridRot))
                {
                    p.Phase = Phase.Loading;
                    return;
                }
                Vector3 pos = ground + Vector3.up * carHeight;
                b.GridPos = pos;
                b.Rot = gridRot;
                // Distancia por la carretera desde la casilla (detrás de la salida puede ser negativa).
                b.Distance = b.GridDistance = Track.StartDistance - Grid.Back(slot);
                Track.Sample(b.Distance, out Vector3 onPath, out Vector3 tan);
                b.Lateral = Vector3.Dot(pos - onPath, Vector3.Cross(Vector3.up, tan).normalized);
                b.Lane = Random.Range(-0.7f, 0.7f);
                b.Speed = 0f;
                b.MaxSpeed = Random.Range(17f, 25f);
                b.DnfAt = Random.value < 0.2f ? Random.Range(0.3f, 0.8f) : -1f;
                b.ReadyAt = now + Random.Range(1.5f, 6f);
                b.StartedAt = -1f;
                b.OnGrid = true;
                p.Buffer.Clear();
                p.FinishMs = -1;
                p.Progress = 0f;
                p.Phase = Phase.PreStage;
            }

            bool started = GoReceived && LocalPhase >= Phase.Racing;
            if (!started)
            {
                if (p.Phase < Phase.Ready && now >= b.ReadyAt) p.Phase = Phase.Ready;
                SendBotSnap(p, b, now, 0f, b.GridPos);
                return;
            }

            if (b.StartedAt < 0f) { b.StartedAt = now; p.Phase = Phase.Racing; }
            bool paused = em.status == EventStatusEnums.EventStatus.PAUSED;
            float dt = paused ? 0f : Time.deltaTime;

            // Velocidad según la curvatura de los próximos metros.
            Track.Sample(b.Distance, out _, out Vector3 t0);
            Track.Sample(b.Distance + 30f, out _, out Vector3 t1);
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(t0, Vector3.up), Vector3.ProjectOnPlane(t1, Vector3.up));
            float target = b.MaxSpeed * Mathf.Clamp(1f - angle / 100f, 0.35f, 1f);
            if (dt > 0f) b.Braking = b.Speed > target + 0.5f;
            b.Speed = Mathf.MoveTowards(b.Speed, target, (b.Speed < target ? 4.5f : 9f) * dt);
            // Tras un golpe lateral: se desliza, se frena y vuelve poco a poco a su carril.
            b.PushOffset = Mathf.Clamp(b.PushOffset + b.PushVel * dt, -6f, 6f);
            b.PushVel = Mathf.MoveTowards(b.PushVel, 0f, 8f * dt);
            if (Mathf.Abs(b.PushVel) < 0.1f) b.PushOffset = Mathf.MoveTowards(b.PushOffset, 0f, 0.8f * dt);
            b.Distance += b.Speed * dt;

            float progress = Mathf.Clamp01((b.Distance - Track.StartDistance) / Mathf.Max(1f, Track.EndDistance - Track.StartDistance));
            p.Progress = progress;
            if (b.DnfAt > 0f && progress >= b.DnfAt)
            {
                p.Phase = Phase.Dnf;
                p.FinishMs = -1;
                b.Speed = 0f;
                Plugin.Log.LogInfo(p.Name + " retires (test).");
            }
            else if (b.Distance >= Track.EndDistance)
            {
                p.Phase = Phase.Finished;
                p.FinishMs = Mathf.RoundToInt((now - b.StartedAt) * 1000f);
                b.Speed = 0f;
                Plugin.Log.LogInfo($"{p.Name} finishes: {p.FinishMs} ms (test).");
            }
            SendBotSnap(p, b, now, b.Speed);
        }

        /// <summary>Calcula la pose del piloto de prueba y la mete en su búfer como si llegara por red.</summary>
        void SendBotSnap(Peer p, Bot b, float now, float speed, Vector3? fixedPos = null)
        {
            if (now < b.NextSnap) return;
            b.NextSnap = now + SnapInterval;

            Vector3 pos, vel;
            Quaternion rot;
            if (fixedPos.HasValue || b.StartedAt < 0f)
            {
                pos = fixedPos ?? b.GridPos;
                rot = b.Rot;
                vel = Vector3.zero;
            }
            else
            {
                Track.Sample(b.Distance - 4f, out Vector3 back, out _);
                Track.Sample(b.Distance + 4f, out Vector3 ahead, out _);
                Track.Sample(b.Distance, out Vector3 mid, out _);
                Vector3 tan = ahead - back;
                tan = tan.sqrMagnitude > 0.01f ? tan.normalized : b.Rot * Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
                float run = b.Distance - b.GridDistance;
                float lateral = Mathf.Lerp(b.Lateral, b.Lane, Mathf.Clamp01(run / 80f));
                lateral += b.PushOffset;
                pos = mid + right * lateral;
                float g = GroundY(pos, pos.y);
                Vector3 normal = Vector3.up;
                if (!float.IsNaN(g)) pos.y = g + carHeight;
                if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<RemoteCarTag>() == null)
                    normal = hit.normal;
                Vector3 fwd = Vector3.ProjectOnPlane(tan, normal);
                rot = fwd.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(fwd, normal) : b.Rot;
                b.Rot = rot;
                vel = fwd.normalized * speed + right * b.PushVel;
            }

            var s = new Snapshot
            {
                Time = now,
                Position = pos,
                Rotation = rot,
                Velocity = vel,
                Progress = p.Progress,
                WheelSpeed = speed / 0.32f,
                Steer = 0f,
                // Frena al reducir y con el coche parado (parrilla, meta), como un piloto de verdad.
                Flags = b.Braking || speed < 0.1f ? Snapshot.FlagBrake : (byte)0,
            };
            OnSnapshot(p, s, now);
        }

        /// <summary>Altura del terreno (el impacto más cercano a la altura esperada), ignorando coches.</summary>
        float GroundY(Vector3 at, float expectedY)
        {
            var hits = Physics.RaycastAll(new Vector3(at.x, expectedY + 6f, at.z), Vector3.down, 16f, ~0, QueryTriggerInteraction.Ignore);
            var em = ExistingEventManager();
            var local = em?.playerManager?.PlayerObject ? em.playerManager.PlayerObject.transform : null;
            float best = float.NaN, bestErr = float.MaxValue;
            foreach (var h in hits)
            {
                if (local && h.collider.transform.IsChildOf(local)) continue;
                if (h.collider.GetComponentInParent<RemoteCarTag>() != null) continue;
                float err = Mathf.Abs(h.point.y - expectedY);
                if (err < bestErr) { bestErr = err; best = h.point.y; }
            }
            return best;
        }
    }
}
