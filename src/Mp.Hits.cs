using System.IO;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Choques entre coches: cada uno nota el choque en su juego (ver LocalCarHits), se queda con su
    /// parte del golpe y envía al otro la suya, que la aplica a su coche.
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>Golpe más fuerte que se acepta (N·s): lo que llegue por encima se recorta.</summary>
        const float MaxHitImpulse = 30000f;

        /// <summary>Envía al dueño del coche con el que has chocado su parte del golpe.</summary>
        internal void SendHit(ulong owner, Vector3 impulse, Vector3 localPoint)
        {
            if (Plan == null || !RaceActive) return;
            if (bots.ContainsKey(owner)) { BotHit(owner, impulse); return; }
            int race = Plan.RaceId;
            Send(new CSteamID(owner), Packet.Build(Msg.Hit, w =>
            {
                w.Write(race);
                w.Write(impulse.x); w.Write(impulse.y); w.Write(impulse.z);
                w.Write(localPoint.x); w.Write(localPoint.y); w.Write(localPoint.z);
            }), true);
        }

        void OnHit(Peer from, BinaryReader r)
        {
            int race = r.ReadInt32();
            var impulse = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var point = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (Plan == null || race != Plan.RaceId || !RaceActive || !Plan.Collisions) return;
            if (!Snapshot.Valid(impulse) || !Snapshot.Valid(point) || point.sqrMagnitude > 10f * 10f)
                throw new InvalidDataException("hit");
            var car = ExistingEventManager()?.playerManager?.PlayerObject;
            var hits = car ? car.GetComponent<LocalCarHits>() : null;
            if (hits) hits.ApplyRemoteHit(from.Id.m_SteamID, Vector3.ClampMagnitude(impulse, MaxHitImpulse), point);
        }

        /// <summary>
        /// Piloto de prueba: el golpe le cambia la velocidad a lo largo del tramo y lo empuja hacia un
        /// lado (luego vuelve a su carril).
        /// </summary>
        void BotHit(ulong id, Vector3 impulse)
        {
            if (!bots.TryGetValue(id, out var b)) return;
            float mass = Peers.TryGetValue(id, out var p) && p.Car != null && p.Car.Root
                ? Mathf.Max(1f, p.Car.Root.GetComponent<Rigidbody>().mass) : 800f;
            Vector3 forward = b.Rot * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float dv = Vector3.Dot(impulse, forward) / mass, side = Vector3.Dot(impulse, right) / mass;
            b.Speed = Mathf.Max(0f, b.Speed + dv);
            b.PushVel = Mathf.Clamp(b.PushVel + side, -15f, 15f);
            Plugin.Log.LogInfo($"Hit to {p?.Name}: {dv:+0.0;-0.0} m/s ahead, {side:+0.0;-0.0} m/s sideways.");
        }
    }
}
