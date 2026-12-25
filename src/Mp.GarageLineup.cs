using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Garaje en 3D: los coches de los demás pilotos aparcados junto al tuyo (el del menú del juego),
    /// con su librea y cambiando en directo, y una cámara más alta y alejada que los encuadra a todos
    /// a la derecha de los menús.
    /// </summary>
    public sealed partial class Mp
    {
        readonly Dictionary<ulong, RemoteCar> lineup = new Dictionary<ulong, RemoteCar>();
        readonly Dictionary<ulong, string> lineupKeys = new Dictionary<ulong, string>();
        readonly Dictionary<ulong, Vector3> lineupSlots = new Dictionary<ulong, Vector3>();
        string lineupFrameKey;
        float lineupFrameAt;
        float nextLineup;
        Coroutine lineupMove;

        /// <summary>El coche que muestra el menú del juego (el tuyo).</summary>
        GameObject DisplayedCar(out Quaternion defaultRot)
        {
            defaultRot = Quaternion.identity;
            var chooser = CarChooser();
            if (!chooser || chooser.AllCars == null) return null;
            foreach (var d in chooser.AllCars)
                if (d != null && d.isSelected && d.CarGameObject && d.CarGameObject.activeInHierarchy)
                {
                    defaultRot = Quaternion.Euler(d.GetDefaultCarRotation());
                    return d.CarGameObject;
                }
            return null;
        }

        static bool WorldBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Coloca, cambia o quita los coches de los demás y reencuadra la cámara.</summary>
        void TickLineup(float now)
        {
            if (!GarageScreenOpen || Plan == null) { ClearLineup(); return; }
            if (now < nextLineup) return;
            nextLineup = now + 0.2f;
            var mine = DisplayedCar(out Quaternion rot);
            if (!mine || !WorldBounds(mine, out Bounds mineBounds)) return;

            // Plazas en fila junto a tu coche, en el orden de la sala.
            var members = Members();
            int myIndex = Mathf.Max(0, members.FindIndex(m => m == Me));
            Vector3 right = rot * Vector3.right;
            float spacing = Mathf.Max(mineBounds.size.x, mineBounds.size.z) * 0.8f;
            Vector3 origin = mine.transform.position;

            var wanted = new HashSet<ulong>();
            lineupSlots.Clear();
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                Vector3 slot = origin + right * ((i - myIndex) * spacing);
                lineupSlots[m.m_SteamID] = slot;
                if (m == Me || !Peers.TryGetValue(m.m_SteamID, out var p)) continue;
                if (p.Phase != Phase.Garage || p.RaceId != Plan.RaceId || string.IsNullOrEmpty(p.CarPrefab)) continue;
                wanted.Add(m.m_SteamID);

                var livery = PeerLivery(p);
                string key = p.CarPrefab + "|" + RemoteCar.LiveryKeyOf(livery);
                lineup.TryGetValue(m.m_SteamID, out var car);
                if (car != null && car.Root && lineupKeys.TryGetValue(m.m_SteamID, out var old) && old == key)
                {
                    if ((car.Root.transform.position - slot).sqrMagnitude > 0.01f) Place(car, slot, rot, mine, mineBounds);
                    continue;
                }
                car?.Destroy();
                try
                {
                    car = RemoteCar.Create(p.CarPrefab, livery, slot, rot, false);
                    if (car != null) Place(car, slot, rot, mine, mineBounds);
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning("Garaje: no se pudo mostrar el coche de " + p.Name + ": " + e.Message);
                    car = null;
                }
                lineup[m.m_SteamID] = car;
                lineupKeys[m.m_SteamID] = key;
            }
            foreach (var id in new List<ulong>(lineup.Keys))
            {
                if (wanted.Contains(id)) continue;
                lineup[id]?.Destroy();
                lineup.Remove(id);
                lineupKeys.Remove(id);
            }

            // Cámara: se reencuadra cuando cambia el número de coches (tras el acercamiento del juego).
            string frameKey = members.Count + "|" + wanted.Count;
            if (frameKey != lineupFrameKey) { lineupFrameKey = frameKey; lineupFrameAt = now + 0.6f; }
            if (lineupFrameAt > 0f && now >= lineupFrameAt)
            {
                lineupFrameAt = -1f;
                FrameLineup(mineBounds);
            }
        }

        /// <summary>Misma escala y altura que tu coche (el del menú puede ser una maqueta a escala).</summary>
        static void Place(RemoteCar car, Vector3 slot, Quaternion rot, GameObject mine, Bounds mineBounds)
        {
            var t = car.Root.transform;
            t.SetPositionAndRotation(slot, rot);
            t.localScale = mine.transform.lossyScale;
            if (WorldBounds(car.Root, out Bounds b)) t.position += Vector3.up * (mineBounds.min.y - b.min.y);
        }

        /// <summary>Cámara elevada mirando hacia abajo, con todos los coches a la derecha de los menús.</summary>
        void FrameLineup(Bounds mineBounds)
        {
            var cam = Camera.main;
            if (!cam || lineupSlots.Count == 0) return;
            var group = mineBounds;
            foreach (var s in lineupSlots.Values) group.Encapsulate(new Bounds(s + Vector3.up * mineBounds.extents.y, mineBounds.size));

            float yaw = cam.transform.eulerAngles.y;
            float pitch = cam.transform.eulerAngles.x;
            if (pitch > 180f) pitch -= 360f;
            pitch = Mathf.Clamp(pitch, 32f, 50f);
            var camRot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 fwd = camRot * Vector3.forward, camRight = camRot * Vector3.right;

            // Ancho del grupo visto desde la cámara.
            float width = 0f;
            foreach (var s in lineupSlots.Values)
                width = Mathf.Max(width, Mathf.Abs(Vector3.Dot(s - group.center, camRight)) * 2f);
            width += Mathf.Max(mineBounds.size.x, mineBounds.size.z) * 1.4f;

            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * cam.aspect;
            // Los coches ocupan el 60 % derecho de la pantalla (a la izquierda están los menús).
            float dist = Mathf.Max(width / (0.6f * 2f * halfW), group.size.y * 3f);
            float visibleW = 2f * dist * halfW;
            Vector3 look = group.center - camRight * (visibleW * 0.17f) + Vector3.up * (dist * halfH * 0.15f);
            Vector3 pos = look - fwd * dist;

            if (lineupMove != null) StopCoroutine(lineupMove);
            lineupMove = StartCoroutine(MoveCamera(cam.transform, pos, camRot, 0.8f));
        }

        /// <summary>Desplaza la cámara con suavizado (en tiempo real: el menú puede ir sin escala de tiempo).</summary>
        System.Collections.IEnumerator MoveCamera(Transform cam, Vector3 pos, Quaternion rot, float seconds)
        {
            Vector3 p0 = cam.position;
            Quaternion r0 = cam.rotation;
            for (float t = 0f; t < 1f && cam && GarageScreenOpen; t += Time.unscaledDeltaTime / seconds)
            {
                float k = t * t * (3f - 2f * t);
                cam.SetPositionAndRotation(Vector3.Lerp(p0, pos, k), Quaternion.Slerp(r0, rot, k));
                yield return null;
            }
            if (cam && GarageScreenOpen) cam.SetPositionAndRotation(pos, rot);
            lineupMove = null;
        }

        void ClearLineup()
        {
            if (lineup.Count == 0 && lineupFrameKey == null) return;
            foreach (var c in lineup.Values) c?.Destroy();
            lineup.Clear();
            lineupKeys.Clear();
            lineupSlots.Clear();
            lineupFrameKey = null;
            lineupFrameAt = -1f;
        }

        /// <summary>Posición en pantalla (0–1) del coche de un piloto, para ordenar sus nombres.</summary>
        internal float LineupScreenX(ulong id, float fallback)
        {
            var cam = Camera.main;
            if (!cam || !lineupSlots.TryGetValue(id, out var slot)) return fallback;
            var v = cam.WorldToViewportPoint(slot);
            return v.z > 0f ? v.x : fallback;
        }
    }
}
