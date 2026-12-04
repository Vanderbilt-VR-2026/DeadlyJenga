using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class BlockSpiresTwinLayout
    {
        public const string Preset = "block-spires-twin-island";
        public const int BlockCount = 1582;
        public const float CenterX = 8;
        internal static readonly Vector2 Size = new(39, 20);

        // Blender positions with Y and Z exchanged. Palette letters are in bottom-to-top bearing order.
        public readonly struct Column
        {
            public readonly string Name;
            public readonly float X, Z;
            public readonly string Colors;
            public Column(string name, float x, float z, string colors)
            { Name = name; X = x; Z = z; Colors = colors; }
        }

        public static IReadOnlyList<Column> Columns => columns;

        internal static void ConfigureQuakeKnee(string column, MagneticBlock support)
        {
            // Only peripheral columns release in this pass. The base cube and both main towers keep their original strength.
            switch (column)
            {
                case "Needle 20": support.ConfigureQuakeBearing(6f, 1.65f); break;
                case "East Needle 06": support.ConfigureQuakeBearing(6f, 2.15f); break;
                case "Needle 22": support.ConfigureQuakeBearing(12f, 3.5f); break;
                case "East Needle 07": support.ConfigureQuakeBearing(12f, 4.6f); break;
            }
        }

        public static List<CastlePlacement> Build()
        {
            var layout = new List<CastlePlacement>(BlockCount);
            foreach (var column in columns)
            {
                for (int course = 0; course < column.Colors.Length; course++)
                {
                    var section = column.Colors[course] switch
                    {
                        'R' => CastleSection.Corner,
                        'G' => CastleSection.Wall,
                        _ => CastleSection.Keep
                    };
                    layout.Add(new CastlePlacement(new Vector3(column.X, course + .5f, column.Z),
                        Quaternion.identity, section, course, Vector3.one));
                }
            }
            return layout;
        }

        static readonly Column[] columns =
        {
            new("Core 01", -1.5375000f, -1.5375000f, "GGRGGGRRRLRGGGGRGRLLRGG"),
            new("Core 02", -0.5125000f, -1.5375000f, "GLRGRGRGRGLLRGGLLGLLGGLL"),
            new("Core 03", 0.5125000f, -1.5375000f, "GGRLLGLLGGLRLRGGLLRRGGRL"),
            new("Core 04", 1.5375000f, -1.5375000f, "GGRGLRGRLRGGGRLLRLRGGG"),
            new("Core 05", -1.5375000f, -0.5125000f, "GRRRGLGGLLRLGLLGGGGLGGLGR"),
            new("Core 06", -0.5125000f, -0.5125000f, "RGGLGLRLGGLRLGGLGLGRGLRGGGG"),
            new("Core 07", 0.5125000f, -0.5125000f, "LGGLGLGRGGGGGGGGLLLRGLLRRL"),
            new("Core 08", 1.5375000f, -0.5125000f, "LRRGRGRGLRGLRRGLLGLLRLLL"),
            new("Core 09", -1.5375000f, 0.5125000f, "LGGRLGGLRLLRRRGGRLRLGLGL"),
            new("Core 10", -0.5125000f, 0.5125000f, "LGGGGGLRGGGRLLGRRRRRGLLLRL"),
            new("Core 11", 0.5125000f, 0.5125000f, "GRGRLGGGGGRGRLGGGGGRRGLLRL"),
            new("Core 12", 1.5375000f, 0.5125000f, "GLGLGRLLLRRLLRGRLGGLGGGGR"),
            new("Core 13", -1.5375000f, 1.5375000f, "GGGLRRRRRLLRLRLGLRLRGG"),
            new("Core 14", -0.5125000f, 1.5375000f, "GRLGLLLGGRGGGRLRLGLRGGGR"),
            new("Core 15", 0.5125000f, 1.5375000f, "GLLRLLLLGLRLRLGLRGG"),
            new("Core 16", 1.5375000f, 1.5375000f, "RGLLLGGRRGRRLLGRRRRLGR"),
            new("Core 17", 0.5125000f, 2.5625000f, "RRLGGGRGRRLG"),
            new("Core 18", 0.5125000f, 3.5875001f, "RLLRR"),
            new("Core 19", 0.5125000f, 4.6125002f, "R"),
            new("Needle 20", -8.3999996f, 1.9000000f, "RRRGLRRGRGLGGLGGR"),
            new("Needle 21", -8.1999998f, -3.8000000f, "GLRRLRLLRGLL"),
            new("Needle 22", -6.8000002f, -6.3000002f, "GGLLGLRRLRGRLGLGRRR"),
            new("Needle 23", -2.9000001f, -7.1999998f, "GRRGGLGG"),
            new("Needle 24", 2.5999999f, -7.0000000f, "GLRGRGRLRGLLRLGGLL"),
            new("Needle 25", 6.0000000f, -5.8000002f, "GGRLRGGRGGLRLL"),
            new("Needle 26", 8.5000000f, -3.9000001f, "RGGGLGLGLRGGLGGGRR"),
            new("Needle 27", 8.3000002f, 0.5000000f, "RLRRLGGLLL"),
            new("Needle 28", 7.5000000f, 3.0999999f, "RGRLGRLRGLGRLRGGLLGRGGG"),
            new("Needle 29", 6.5000000f, 5.5999999f, "RGGGRRRGGLRGGRG"),
            new("Needle 30", 4.3000002f, 6.5999999f, "RLGGRLLLLGRLGLGGLLLL"),
            new("Needle 31", 2.5999999f, 6.4000001f, "LGGRRLRRLRLRRGLRRLGRGLGGL"),
            new("Needle 32", -1.8000000f, 6.6999998f, "LRGLLGGGGRGGGGGLRGRG"),
            new("Needle 33", -4.6999998f, 5.8000002f, "LRGRGGRLGLRLRRGRGLLGRLGGLL"),
            new("Needle 34", -6.4000001f, 3.9000001f, "LGGLRGGRLGRRRRGLLLGLGLGR"),
            new("Needle 35", -9.3999996f, -0.8000000f, "LRLLGGLGRGLGLLGRLGRR"),
            new("Needle 36", -5.6999998f, -1.7000000f, "RRLGRRRLR"),
            new("Needle 37", 5.3000002f, -1.2000000f, "RLGRLRLRGLR"),
            new("East Core 01", 15.4624996f, 1.9375000f, "GRLGLRLGRLRGRGLGLRGRGL"),
            new("East Core 02", 16.4874992f, 1.9375000f, "RGRGRLRGRLGRLRGLRGRGLRGR"),
            new("East Core 03", 17.5125008f, 1.9375000f, "RGRGRLRLRGLGLGRLGRGRGRGLGL"),
            new("East Core 04", 18.5375004f, 1.9375000f, "LGRLGLRGRGRLGRLGRGRLRGRLG"),
            new("East Core 05", 15.4624996f, 0.9125000f, "LRGLRGLGLRGRLGRLRLGRLGR"),
            new("East Core 06", 16.4874992f, 0.9125000f, "LRGRLGLRLGLRLRGRGRLGLRLGR"),
            new("East Core 07", 17.5125008f, 0.9125000f, "LGLGRGRGLGLGRGLGRGRLGRLRGR"),
            new("East Core 08", 18.5375004f, 0.9125000f, "RGLGRLRLRGRGLGLRGRGRGRGR"),
            new("East Core 09", 15.4624996f, -0.1125000f, "LGLRGRLRLGRGRLGLGLGLG"),
            new("East Core 10", 16.4874992f, -0.1125000f, "GLRLRGRLRGLGLRGRGLRGRLRG"),
            new("East Core 11", 17.5125008f, -0.1125000f, "LGLRLRGLGLGRLRLGRLRGLRGRG"),
            new("East Core 12", 18.5375004f, -0.1125000f, "GRLRGRLRLGLGRGLGLGRGLR"),
            new("East Core 13", 15.4624996f, -1.1375000f, "GLRGLRGLGLGRLGLRGLG"),
            new("East Core 14", 16.4874992f, -1.1375000f, "GRGLGLGLRGRLGRLRGRLR"),
            new("East Core 15", 17.5125008f, -1.1375000f, "LRGRGRLRLRLRLGLRGLRLGR"),
            new("East Core 16", 18.5375004f, -1.1375000f, "GRGLGLGLRLRGRLRLGLRG"),
            new("East Core 17", 16.4874992f, -2.1624999f, "GLGLRLRGLGRL"),
            new("East Core 18", 16.4874992f, -3.1875000f, "RLGLG"),
            new("East Core 19", 16.4874992f, -4.2125001f, "G"),
            new("East Block 1x2 A A", 11.0000000f, -4.5999999f, "LRGRGLGRLRGLRGRGR"),
            new("East Block 1x2 A B", 12.0249996f, -4.5999999f, "LGRGLRGRGLRGLRGL"),
            new("East Block 1x2 B A", 22.2000008f, 3.5999999f, "LGRLGRLRLGLGLGRGRLGLG"),
            new("East Block 1x2 B B", 22.2000008f, 4.6250000f, "LGRGRLGLGRLGRLRGLRGR"),
            new("East Block 1x2 C A", 18.6000004f, -5.5999999f, "RLGRLGRLRG"),
            new("East Block 1x2 C B", 19.6250000f, -5.5999999f, "LGRGLRGLRL"),
            new("East Block 2x2 A A", 21.6000004f, -2.5999999f, "RGLGRLRLGLGRLGLGRLR"),
            new("East Block 2x2 A B", 22.6250000f, -2.5999999f, "LRGLGRLRGLGLGRGRL"),
            new("East Block 2x2 A C", 21.6000004f, -1.5750000f, "RGRLGRLRLGLRGRLGRGL"),
            new("East Block 2x2 A D", 22.6250000f, -1.5750000f, "GLRGRGLRLRGLGRLGRLR"),
            new("East Block 2x2 B A", 11.8000002f, 3.5999999f, "GLGLRLGLGLRLGLRGRGLRG"),
            new("East Block 2x2 B B", 12.8249998f, 3.5999999f, "RGLGRLRGLGRGLGLGLRLR"),
            new("East Block 2x2 B C", 11.8000002f, 4.6250000f, "GRLGLRLRLGRGRLRLRGRG"),
            new("East Block 2x2 B D", 12.8249998f, 4.6250000f, "RGLRGLGRLRLRLGLGRLGLRLG"),
            new("West Block 2x2 A A", -4.0000000f, -4.5999999f, "GRLRLRGRGRLR"),
            new("West Block 2x2 A B", -2.9749999f, -4.5999999f, "LGLRLGRGLGLR"),
            new("West Block 2x2 A C", -4.0000000f, -3.5750000f, "LGRGLRLGRGRL"),
            new("West Block 2x2 A D", -2.9749999f, -3.5750000f, "LRGRGRLGLGLGL"),
            new("West Block 1x2 A A", 3.9000001f, -3.8000000f, "RGRGLRLRGRLGR"),
            new("West Block 1x2 A B", 4.9250002f, -3.8000000f, "RGRGRLRGRGRG"),
            new("West Block 1x2 B A", -3.4000001f, 2.8000000f, "LGRLRLGLRLRGRGLRL"),
            new("West Block 1x2 B B", -3.4000001f, 3.8250000f, "GLRGRGLRLGLGLRGLGL"),
            new("East Needle 01", 11.2740002f, 0.3330000f, "LRLGLGLGL"),
            new("East Needle 02", 12.5749998f, -2.1420000f, "RLRLRGLGLGLGLGRLGLRLRLGR"),
            new("East Needle 03", 15.5249996f, 5.4860001f, "LRLRGLGRLGRGLG"),
            new("East Needle 04", 24.7019997f, 0.4200000f, "RLGRGRGLRGLRGRGLGRGL"),
            new("East Needle 05", 19.4890003f, 5.8520002f, "RGRGLGLR"),
            new("East Needle 06", 22.1730003f, 1.0480000f, "RGLRGRGRLGLRLRGRG"),
            new("East Needle 07", 15.0509996f, -6.5330000f, "GRLGRLGLRLGRGLRLRLGRGR"),
            new("East Needle 08", 9.9420004f, -1.8030000f, "RGRLGLRLRGL"),
        };
    }
}
