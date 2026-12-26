using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    public sealed partial class Mp
    {
        void OnSnapshot(Peer peer, Snapshot s, float now)
        {
            // Desde la sala, de la carrera en marcha solo interesa el progreso (para la clasificación).
            if (Plan == null && LiveRace != null && peer.RaceId == LiveRace.RaceId) { peer.Progress = s.Progress; return; }
            if (Plan == null || peer.RaceId != Plan.RaceId) return;
            float offset = now - s.Time;
            // Estimación del desfase de reloj: el mínimo observado (≈ latencia mínima), con deriva lenta.
            if (float.IsNaN(peer.ClockOffset) || offset < peer.ClockOffset) peer.ClockOffset = offset;
            else peer.ClockOffset += Mathf.Min(offset - peer.ClockOffset, 0.0005f);

            var buf = peer.Buffer;
            int i = buf.Count;
            while (i > 0 && buf[i - 1].Time > s.Time) i--;
            if (i > 0 && Mathf.Approximately(buf[i - 1].Time, s.Time)) return;
            buf.Insert(i, s);
            if (buf.Count > 40) buf.RemoveRange(0, buf.Count - 40);
            peer.Progress = s.Progress;
        }

        void UpdateRemoteCars(float now)
        {
            var em = ExistingEventManager();
            var local = em?.playerManager?.PlayerObject ? em.playerManager.PlayerObject.transform : null;
            bool collisions = Plan.Collisions;
            foreach (var p in Peers.Values)
            {
                // Quien abandona desaparece (no queda como obstáculo en la parrilla o en el tramo).
                bool wanted = p.RaceId == Plan.RaceId && p.Buffer.Count > 0 && p.Phase >= Phase.Loading && p.Phase != Phase.Dnf
                              && !string.IsNullOrEmpty(p.CarPrefab) && now - p.LastSeen < 5f;
                if (!wanted)
                {
                    if (p.Car != null && p.Phase == Phase.Dnf) { p.Car.Destroy(); p.Car = null; }
                    if (p.Car != null && now - p.LastSeen >= 5f) { p.Car.Destroy(); p.Car = null; }
                    continue;
                }
                if (p.Car == null || !p.Car.Root || p.Car.Prefab != p.CarPrefab && p.Car.Prefab != "Car_Mini")
                {
                    p.Car?.Destroy();
                    var last = p.Buffer[p.Buffer.Count - 1];
                    var livery = PeerLivery(p);
                    try
                    {
                        p.Car = RemoteCar.Create(p.CarPrefab, livery, last.Position, last.Rotation, collisions);
                        if (p.Car != null) p.Car.Root.GetComponent<RemoteCarTag>().Owner = p.Id.m_SteamID;
                        Plugin.Log.LogInfo("Remote car created: " + p.CarPrefab);
                    }
                    catch (System.Exception e)
                    {
                        Plugin.Log.LogError("Could not create the remote car: " + e);
                        p.CarPrefab = ""; // no reintentar en bucle
                    }
                    if (p.Car == null) continue;
                }
                // La librea puede llegar o cambiar después de crear el coche.
                var current = PeerLivery(p);
                if (p.Car.Prefab == p.CarPrefab && RemoteCar.LiveryKeyOf(current) != p.Car.LiveryKey)
                    p.Car.ApplyLivery(p.CarPrefab, current);
                p.Car.SetMass(p.Mass);
                p.Car.Update(p, now, local);
            }
        }

        static Livery PeerLivery(Peer p)
        {
            if (string.IsNullOrEmpty(p.LiveryName) && string.IsNullOrEmpty(p.LiveryPath)) return null;
            return new Livery(p.LiveryName, p.LiveryPath, (Livery.LiveryType)p.LiveryType, p.CarPrefab);
        }

        void FixedUpdate()
        {
            if (!RaceActive) return;
            foreach (var p in Peers.Values) p.Car?.FixedUpdate();
        }
    }
}
