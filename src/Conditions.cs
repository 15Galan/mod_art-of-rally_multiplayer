using System.Collections.Generic;
using System.IO;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Condiciones que elige el anfitrión antes de sortearlas: cada valor puede ser «aleatorio».
    /// Se envían en directo a los invitados, que las ven sin poder cambiarlas.
    /// </summary>
    internal sealed class RaceConditions
    {
        public const int Random = -1;

        public int Area;                 // AreaManager.Areas o Random
        public int Scene = Random;       // SceneConstant del tramo o Random
        public Direction Way = Direction.Forward;
        public int Weather = Random;     // ConditionTypes.Weather o Random
        public int CarClass;             // Car.CarClass o Random
        public bool Collisions = true;

        internal enum Direction : byte { Random = 0, Forward = 1, Reverse = 2 }

        /// <summary>Con el país aleatorio, el tramo y el clima también lo son (dependen del país).</summary>
        public bool StageForcedRandom => Area == Random;

        public RaceConditions Clone() => (RaceConditions)MemberwiseClone();

        public void Write(BinaryWriter w)
        {
            w.Write(Area); w.Write(Scene); w.Write((byte)Way); w.Write(Weather); w.Write(CarClass); w.Write(Collisions);
        }

        public static RaceConditions Read(BinaryReader r) => new RaceConditions
        {
            Area = r.ReadInt32(), Scene = r.ReadInt32(), Way = (Direction)r.ReadByte(),
            Weather = r.ReadInt32(), CarClass = r.ReadInt32(), Collisions = r.ReadBoolean(),
        };

        public bool SameAs(RaceConditions o) => o != null && Area == o.Area && Scene == o.Scene && Way == o.Way
            && Weather == o.Weather && CarClass == o.CarClass && Collisions == o.Collisions;

        // ------------------------------------------------------------ datos del juego

        /// <summary>Tramos distintos de un país (uno por escena, con el nombre del sentido normal).</summary>
        internal static List<Stage> ScenesOf(int area)
        {
            var list = new List<Stage>();
            var stages = AreaManager.GetStagesForCurrentArea((AreaManager.Areas)area);
            if (stages == null) return list;
            var seen = new HashSet<int>();
            foreach (var st in stages)
                if (st.IsForwardStage && seen.Add(st.SceneConstant)) list.Add(st);
            foreach (var st in stages) // por si alguna escena solo tiene sentido inverso
                if (seen.Add(st.SceneConstant)) list.Add(st);
            return list;
        }

        internal static Stage FindStage(int area, int scene, bool forward)
        {
            var stages = AreaManager.GetStagesForCurrentArea((AreaManager.Areas)area);
            if (stages == null) return null;
            Stage any = null;
            foreach (var st in stages)
            {
                if (st.SceneConstant != scene) continue;
                if (st.IsForwardStage == forward) return st;
                any = any ?? st;
            }
            return any;
        }

        internal static List<ConditionTypes.Weather> WeathersOf(int area)
            => AreaManager.GetWeatherForCurrentArea((AreaManager.Areas)area) ?? new List<ConditionTypes.Weather>();

        /// <summary>Países en el orden del juego, filtrados por la máscara de países comunes.</summary>
        internal static List<int> AreasIn(int mask)
        {
            var list = new List<int>();
            foreach (var a in AreaManager.GetActiveAreas())
                if ((mask & (1 << (int)a)) != 0) list.Add((int)a);
            return list;
        }
    }
}
