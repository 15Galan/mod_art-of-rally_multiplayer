using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Va en tu coche y reparte los choques con los coches de los demás. Esos coches son copias
    /// cinemáticas (de masa infinita para la física), así que Unity resuelve el choque como contra
    /// una pared: todo el golpe es para ti. Aquí te devuelves la parte que, con las masas de los dos
    /// coches, le correspondería al otro, y se la envías (Msg.Hit) para que la aplique a su coche.
    /// <para>
    /// Cada uno ve al otro con algo de retraso, así que un mismo choque puede notarlo uno solo o los
    /// dos. Para no aplicarlo dos veces: si tú también lo has notado hace poco, el golpe que llega se
    /// ignora (ya tienes tu parte); y si aplicas uno que llega, los choques que notes con ese coche
    /// durante un momento se anulan (es el mismo choque, que llega tarde a tu juego).
    /// </para>
    /// </summary>
    internal sealed class LocalCarHits : MonoBehaviour
    {
        /// <summary>Por debajo de este impulso (N·s) no se reparte nada: roces y contactos en reposo.</summary>
        const float MinImpulse = 50f;
        /// <summary>Margen (s) en el que dos choques con el mismo coche se cuentan como uno.</summary>
        const float SameHitWindow = 0.3f;
        /// <summary>Empuje hacia arriba que se permite en un choque, en veces tu peso.</summary>
        const float MaxLiftFactor = 1.5f;
        /// <summary>Tiempo mínimo entre dos entradas del registro.</summary>
        const float LogInterval = 1f;

        sealed class Pending
        {
            public Vector3 Impulse, PointSum;
            public int Points;
        }

        Rigidbody body;
        float nextLogAt;
        readonly Dictionary<ulong, float> lastLocalHit = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, float> remoteHitUntil = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, Pending> pending = new Dictionary<ulong, Pending>();

        void Awake() => body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision c) => Share(c);
        void OnCollisionStay(Collision c) => Share(c);

        void Share(Collision c)
        {
            if (!body || body.isKinematic) return;
            var other = c.rigidbody;
            var tag = other ? other.GetComponent<RemoteCarTag>() : null;
            if (!tag) return;
            Vector3 j = c.impulse;
            if (j.magnitude < MinImpulse) return;
            // El signo de Collision.impulse no es fiable: el golpe que recibes te aleja del otro coche.
            if (Vector3.Dot(j, body.worldCenterOfMass - other.worldCenterOfMass) < 0f) j = -j;
            Vector3 point = ContactPoint(c);
            float now = Time.realtimeSinceStartup;

            // Sin cuñas: si el otro coche (que sigue su trayectoria pase lo que pase) mete el morro bajo
            // el tuyo, la física solo puede separaros hacia arriba y te lanza por los aires. Del empuje
            // hacia arriba solo queda lo justo para apoyarte en él (tu peso en este paso de física).
            float lift = Vector3.Dot(j, Vector3.up);
            float maxLift = body.mass * -Physics.gravity.y * Time.fixedDeltaTime * MaxLiftFactor;
            if (lift > maxLift)
            {
                Vector3 cut = Vector3.up * (lift - maxLift);
                body.AddForceAtPosition(-cut, point, ForceMode.Impulse);
                j -= cut;
            }
            if (j.magnitude < MinImpulse) return;

            // Ya te ha llegado este choque desde el otro juego: se anula el de aquí.
            if (remoteHitUntil.TryGetValue(tag.Owner, out float until) && now < until)
            {
                body.AddForceAtPosition(-j, point, ForceMode.Impulse);
                return;
            }

            // Choque entre dos masas: a cada coche le toca m_otro / (m_tuya + m_otro) del golpe contra
            // una pared. Te devuelves el resto y el otro recibe lo mismo que tú en sentido contrario.
            float mine = Mathf.Max(1f, body.mass), theirs = Mathf.Max(1f, other.mass);
            float kept = theirs / (mine + theirs);
            body.AddForceAtPosition(-j * (1f - kept), point, ForceMode.Impulse);
            lastLocalHit[tag.Owner] = now;

            if (!pending.TryGetValue(tag.Owner, out var p)) pending[tag.Owner] = p = new Pending();
            p.Impulse += -j * kept;
            p.PointSum += other.transform.InverseTransformPoint(point);
            p.Points++;
        }

        /// <summary>Envía una vez por fotograma lo acumulado en los pasos de física.</summary>
        void Update()
        {
            if (pending.Count == 0) return;
            foreach (var kv in pending)
            {
                var p = kv.Value;
                if (p.Points == 0) continue;
                Mp.I?.SendHit(kv.Key, p.Impulse, p.PointSum / p.Points);
                Log($"Hit sent: {p.Impulse.magnitude:F0} N·s (masses {body.mass:F0} kg and {OtherMass(kv.Key):F0} kg).");
            }
            pending.Clear();
        }

        /// <summary>Te llega tu parte de un choque que ha notado el otro.</summary>
        internal void ApplyRemoteHit(ulong owner, Vector3 impulse, Vector3 localPoint)
        {
            if (!body || body.isKinematic) return;
            float now = Time.realtimeSinceStartup;
            if (lastLocalHit.TryGetValue(owner, out float at) && now - at < SameHitWindow)
            {
                Log($"Hit received and ignored (also seen here): {impulse.magnitude:F0} N·s.");
                return;
            }
            body.AddForceAtPosition(impulse, transform.TransformPoint(localPoint), ForceMode.Impulse);
            remoteHitUntil[owner] = now + SameHitWindow;
            Log($"Hit received: {impulse.magnitude:F0} N·s.");
        }

        float OtherMass(ulong owner)
        {
            var mp = Mp.I;
            return mp != null && mp.Peers.TryGetValue(owner, out var peer) && peer.Car != null && peer.Car.Root
                ? peer.Car.Root.GetComponent<Rigidbody>().mass : 0f;
        }

        void Log(string text)
        {
            if (Time.realtimeSinceStartup < nextLogAt) return;
            nextLogAt = Time.realtimeSinceStartup + LogInterval;
            Plugin.Log.LogInfo(text);
        }

        static Vector3 ContactPoint(Collision c)
        {
            int n = c.contactCount;
            if (n == 0) return c.rigidbody ? c.rigidbody.worldCenterOfMass : Vector3.zero;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < n; i++) sum += c.GetContact(i).point;
            return sum / n;
        }
    }
}
