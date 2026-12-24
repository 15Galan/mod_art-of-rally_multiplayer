using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Progreso a lo largo del tramo usando los "waypoints" del propio juego
    /// (los mismos que usa para la barra de progreso y para recolocar el coche).
    /// </summary>
    internal sealed class StageTrack
    {
        Vector3[] points;
        float[] cumulative;
        float total;
        int startIdx, current;
        float startDist;
        public bool Ready { get; private set; }

        public void Clear()
        {
            Ready = false;
            points = null;
            cumulative = null;
        }

        public void Build(Vector3 carPosition, bool forward)
        {
            Ready = true;
            var parent = GameObject.Find("Waypoints Parent");
            if (!parent) { points = null; return; }
            var list = new List<Vector3>();
            bool skippedFirst = false;
            foreach (Transform t in parent.transform)
            {
                if (!skippedFirst) { skippedFirst = true; continue; } // el juego ignora el primero
                if (t.name.Length > 5 && t.name.Contains("Waypoint")) list.Add(t.position);
            }
            if (list.Count < 2) { points = null; return; }
            if (!forward) list.Reverse();
            points = list.ToArray();
            cumulative = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]);

            // Final del tramo: el waypoint más cercano a la salida contraria.
            var endObj = GameObject.Find(forward ? "SpawnPositionReverse" : "SpawnPositionForward");
            int endIdx = points.Length - 1;
            if (endObj) endIdx = Nearest(endObj.transform.position, 0, points.Length - 1);
            startIdx = Nearest(carPosition, 0, points.Length - 1);
            current = startIdx;
            startDist = Project(carPosition, startIdx);
            total = Mathf.Max(1f, cumulative[Mathf.Max(endIdx, startIdx + 1)] - startDist);
        }

        public float Update(Vector3 pos)
        {
            if (points == null) return 0f;
            int lo = Mathf.Max(0, current - 6), hi = Mathf.Min(points.Length - 1, current + 25);
            int best = Nearest(pos, lo, hi);
            // Si nos hemos alejado mucho (recolocación), búsqueda global.
            if ((points[best] - pos).sqrMagnitude > 80f * 80f) best = Nearest(pos, 0, points.Length - 1);
            current = best;
            return Mathf.Clamp01((Project(pos, best) - startDist) / total);
        }

        int Nearest(Vector3 pos, int lo, int hi)
        {
            int best = lo; float bestD = float.MaxValue;
            for (int i = lo; i <= hi; i++)
            {
                float d = (points[i] - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>Distancia acumulada de la proyección de pos sobre los segmentos vecinos de idx.</summary>
        float Project(Vector3 pos, int idx)
        {
            float bestDist = cumulative[idx];
            float bestErr = (points[idx] - pos).sqrMagnitude;
            for (int s = Mathf.Max(0, idx - 1); s <= Mathf.Min(points.Length - 2, idx); s++)
            {
                Vector3 a = points[s], b = points[s + 1];
                Vector3 ab = b - a;
                float len2 = ab.sqrMagnitude;
                if (len2 < 0.0001f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(pos - a, ab) / len2);
                Vector3 q = a + ab * t;
                float err = (q - pos).sqrMagnitude;
                if (err < bestErr) { bestErr = err; bestDist = cumulative[s] + Mathf.Sqrt(len2) * t; }
            }
            return bestDist;
        }

        public float TotalMeters => total;
    }
}
