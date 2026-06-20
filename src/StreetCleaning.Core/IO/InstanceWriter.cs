using System.Globalization;
using System.Text;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.IO;

/// <summary>Serializes an <see cref="Instance"/> back to the official input text format.</summary>
public static class InstanceWriter
{
    public static string ToText(Instance instance)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(instance.NodeCount).Append(' ')
          .Append(instance.StreetCount).Append(' ')
          .Append(instance.TimeLimit).Append(' ')
          .Append(instance.VehicleCount).Append(' ')
          .Append(instance.Depot).Append(' ')
          .Append(instance.Alpha.ToString("0.####", ci)).Append('\n');

        // Emit the coordinate section only when the instance carries real geometry. The
        // official training instances have none, so by default we match that format.
        if (HasMeaningfulCoordinates(instance))
        {
            foreach (var j in instance.Junctions)
                sb.Append(j.X.ToString("0.######", ci)).Append(' ')
                  .Append(j.Y.ToString("0.######", ci)).Append('\n');
        }

        foreach (var s in instance.Streets)
        {
            sb.Append(s.A).Append(' ')
              .Append(s.B).Append(' ')
              .Append(s.TwoWay ? 2 : 1).Append(' ')
              .Append(s.TraversalTime).Append(' ')
              .Append(s.Length).Append(' ')
              .Append(s.Category switch
              {
                  StreetCategory.Mandatory => 'M',
                  StreetCategory.Optional => 'O',
                  _ => 'C',
              }).Append(' ')
              .Append(s.Requirement).Append('\n');
        }

        for (int i = 0; i < instance.Fleet.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(instance.Fleet[i].Code());
        }
        sb.Append('\n');
        return sb.ToString();
    }

    public static void WriteFile(string path, Instance instance) =>
        File.WriteAllText(path, ToText(instance), new UTF8Encoding(false));

    private static bool HasMeaningfulCoordinates(Instance instance)
    {
        foreach (var j in instance.Junctions)
            if (j.X != 0.0 || j.Y != 0.0) return true;
        return false;
    }
}
