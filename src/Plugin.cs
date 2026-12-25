using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("artofrally.exe")]
    [BepInProcess("artofrally.x64")]
    [BepInProcess("artofrally")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "es.srgalan.artofrally.multijugador";
        public const string Name = "Multijugador";
        public const string Version = "1.0.0";

        /// <summary>Versión del protocolo de red. Todos los jugadores deben tener la misma.</summary>
        public const int ProtocolVersion = 6;

        internal static ManualLogSource Log;
        internal static BepInEx.Configuration.ConfigEntry<bool> TestDrivers;

        private void Awake()
        {
            Log = Logger;
            TestDrivers = Config.Bind("Pruebas", "PilotosDePrueba", false,
                "Muestra en la sala el botón para añadir pilotos simulados (solo el anfitrión). Para probar el mod sin amigos.");
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            var root = new GameObject("Multijugador");
            DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.AddComponent<Mp>();

            Logger.LogInfo($"Multijugador {Version} cargado.");
        }
    }
}
