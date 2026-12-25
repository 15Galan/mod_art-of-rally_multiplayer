using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("artofrally.exe")]
    [BepInProcess("artofrally.x64")]
    [BepInProcess("artofrally")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "es.srgalan.artofrally.multiplayer";
        public const string Name = "Multiplayer";
        /// <summary>Versión del mod: la de &lt;Version&gt; en ArtOfRallyMultiplayer.csproj.</summary>
        public const string Version = BuildVersion.Version;

        /// <summary>Versión del protocolo de red. Todos los jugadores deben tener la misma.</summary>
        public const int ProtocolVersion = 6;

        internal static ManualLogSource Log;
        internal static BepInEx.Configuration.ConfigEntry<bool> TestDrivers;
        internal static BepInEx.Configuration.ConfigEntry<bool> CheckForUpdates;

        private void Awake()
        {
            Log = Logger;
            TestDrivers = Config.Bind("Testing", "TestDrivers", false,
                "Muestra en la sala el botón para añadir pilotos simulados (solo el anfitrión). Para probar el mod sin amigos.");
            CheckForUpdates = Config.Bind("Updates", "CheckForUpdates", true,
                "Al arrancar, busca en GitHub una versión nueva del mod y ofrece instalarla.");
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            var root = new GameObject("Multiplayer");
            DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.AddComponent<Mp>();

            Logger.LogInfo($"Multiplayer {Version} loaded.");
        }
    }
}
