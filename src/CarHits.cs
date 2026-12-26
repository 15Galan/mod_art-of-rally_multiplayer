using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Va en tu coche y reparte los choques con los coches de los demás. Esos coches son copias
    /// cinemáticas (de masa infinita para la física), así que Unity resuelve el choque como contra
    /// una pared: todo el golpe es para ti. Aquí te devuelves la parte que, con las masas de los dos
    /// coches, le correspondería al otro.
    /// </summary>
    internal sealed class LocalCarHits : MonoBehaviour
    {
        /// <summary>Por debajo de este impulso (N·s) no se reparte nada: roces y contactos en reposo.</summary>
        const float MinImpulse = 50f;
        /// <summary>Tiempo mínimo entre dos entradas del registro para el mismo coche.</summary>
        const float LogInterval = 1f;

        Rigidbody body;
        float nextLogAt;

        void Awake() => body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision c) => Share(c, true);
        void OnCollisionStay(Collision c) => Share(c, false);

        void Share(Collision c, bool first)
        {
            if (!body || body.isKinematic) return;
            var other = c.rigidbody;
            if (!other || !other.GetComponent<RemoteCarTag>()) return;
            Vector3 j = c.impulse;
            if (j.magnitude < MinImpulse) return;
            // El signo de Collision.impulse no es fiable: el golpe que recibes te aleja del otro coche.
            if (Vector3.Dot(j, body.worldCenterOfMass - other.worldCenterOfMass) < 0f) j = -j;

            // Choque entre dos masas: te corresponde m_otro / (m_tuya + m_otro) del golpe contra una
            // pared. Se devuelve el resto (con coches iguales, la mitad).
            float mine = Mathf.Max(1f, body.mass), theirs = Mathf.Max(1f, other.mass);
            float giveBack = mine / (mine + theirs);
            body.AddForceAtPosition(-j * giveBack, ContactPoint(c), ForceMode.Impulse);

            if (first && Time.realtimeSinceStartup >= nextLogAt)
            {
                nextLogAt = Time.realtimeSinceStartup + LogInterval;
                Plugin.Log.LogInfo($"Hit {other.name}: impulse {j.magnitude:F0} N·s, masses {mine:F0}/{theirs:F0} kg, " +
                    $"{giveBack * 100f:F0}% given back.");
            }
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
