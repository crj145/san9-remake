using San9.Core.Domain;
using San9.Importer.San9PkTc101.Text;

namespace San9.Importer.San9PkTc101;

/// <summary>Initial scenario records for inspection only. No executable, content package or session required.</summary>
public sealed record ScenarioRoster(San9ScenarioDate Date, RosterSite[] Sites, RosterOfficer[] Officers, RosterForce[] Forces)
{
    public static string SimplifiedSearchText(string traditionalName)
    {
        ArgumentNullException.ThrowIfNull(traditionalName);
        return SimplifiedChineseText.SearchText(traditionalName);
    }

    public static ScenarioRoster Read(byte[] scenarioBytes, byte[] messageBytes)
    {
        ArgumentNullException.ThrowIfNull(scenarioBytes);
        ArgumentNullException.ThrowIfNull(messageBytes);
        var table = new San9MessageTable(messageBytes);
        return ReadRecords(new(scenarioBytes), id => OriginalTextDecoder.Decode(table.PlainText(id)).Trim());
    }

    internal static ScenarioRoster ReadRecords(ScenarioSource source, Func<int, string> text)
    {
        var header = source.Read(San9ScenarioArchive.ReadHeader);
        if (header.MapWidth != San9ScenarioSquareArchive.MapWidth || header.MapHeight != San9ScenarioSquareArchive.MapHeight)
            throw new InvalidDataException("Unexpected scenario dimensions.");
        var cities = source.Read(San9ScenarioCityArchive.ReadKnownRecords);
        var zones = source.Read(San9ScenarioZoneArchive.ReadKnownRecords);
        var types = source.Read(San9ScenarioFixedBuildingArchive.ReadKnownRecords);
        var forces = source.Read(San9ScenarioForceArchive.ReadKnownRecords);
        var people = source.Read(San9ScenarioPersonArchive.ReadKnownRecords);
        San9ScenarioSquareArchive.ValidateKnownTopology(
            source.Read(San9ScenarioSquareArchive.ReadKnownRecords), cities, zones);

        int? Owner(int? corps)
        {
            if (corps is not int id) return null;
            for (int depth = 0; depth < forces.Count; depth++)
            {
                int parent = forces[id].RuntimeOwningForceId;
                if (parent == id) return id;
                id = parent;
            }
            throw new InvalidDataException("Circular force ownership.");
        }

        List<RosterSite> sites = [];
        for (int id = 0; id < cities.Count; id++)
        {
            var c = cities[id];
            sites.Add(new(id, text(721 + 2 * c.AuxiliaryId1), c.X, c.Y, 0, Owner(c.ForceId),
                c.Soldiers, c.Durability, c.MaxDurability, c.Population, c.PublicOrder));
        }
        foreach (var z in zones)
        {
            int? type = z.Durability == ushort.MaxValue ? null : z.FixedBuildingId;
            if (z.XCoordinate is not int x || z.YCoordinate is not int y)
            {
                if (type.HasValue) throw new InvalidDataException($"Missing coordinates for building {z.Id}.");
                continue;
            }
            int id = cities.Count + z.Id;
            string name = text(San9ScenarioZoneArchive.GetNameMessageId(z.NameResourceCode));
            sites.Add(new(id, name, x, y, type, type.HasValue ? Owner(z.ForceId) : null,
                z.Soldiers, z.Durability, type is int t ? types[t].MaxDurability : null, null, null));
        }

        var settlements = sites.Where(s => s.Type.HasValue).ToDictionary(s => s.Id);
        List<RosterOfficer> officers = [];
        for (int id = 0; id < people.Count; id++)
        {
            var p = people[id];
            if (id >= 700)
            {
                if (p.StatusCode != (int)OfficerStatus.Dead)
                    throw new InvalidDataException($"Configured expansion officer {id}.");
                continue;
            }
            if (p.StatusId is null || p.FamilyNameResourceCode >= 700 || p.GivenNameResourceCode >= 700)
                throw new InvalidDataException($"Invalid officer {id}.");
            int? owner = null;
            if (p.StatusCode <= (int)OfficerStatus.Serving)
            {
                if (p.LocationId is not int location || !settlements.TryGetValue(location, out var site) ||
                    site.Owner is not int ruler)
                    throw new InvalidDataException($"Missing owner for officer {id}.");
                owner = ruler;
            }
            string name = text(1678 + 4 * p.FamilyNameResourceCode) + text(1679 + 4 * p.GivenNameResourceCode);
            officers.Add(new(id, name, (OfficerStatus)p.StatusCode, p.LocationId, owner,
                new(p.Strength, p.Intelligence, p.Politics, p.Command)));
        }

        List<RosterForce> factions = [];
        foreach (int id in settlements.Values.Select(s => s.Owner).OfType<int>().Distinct().Order())
        {
            var f = forces[id];
            if (f.LeaderId is not int leader || leader >= officers.Count ||
                officers[leader].Owner != id || officers[leader].Status != OfficerStatus.Ruler)
                throw new InvalidDataException($"Inconsistent leader for force {id}.");
            factions.Add(new(id, leader, f.Money, f.Food, f.Trust));
        }
        if (factions.Count != officers.Count(o => o.Status == OfficerStatus.Ruler))
            throw new InvalidDataException("Inconsistent leader count.");
        return new(header.StartDate, sites.ToArray(), officers.ToArray(), factions.ToArray());
    }
}

public sealed record RosterSite(int Id, string Name, int X, int Y, int? Type, int? Owner,
    uint Soldiers, ushort Durability, ushort? MaxDurability, uint? Population, ushort? PublicOrder);
public sealed record RosterOfficer(int Id, string Name, OfficerStatus Status, int? Location, int? Owner,
    OfficerAbilities Abilities);
public sealed record RosterForce(int Id, int Leader, uint Money, uint Food, ushort Trust);
