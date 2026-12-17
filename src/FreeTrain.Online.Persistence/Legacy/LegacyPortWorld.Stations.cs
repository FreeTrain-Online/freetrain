using System.Collections.Immutable;
using System.Globalization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        private sealed class StationPart
        {
            public StationGraph? Graph;
            public readonly List<SpatialEntity> Entities = [];
            public readonly Dictionary<int, long> Buildings = [];
            public readonly List<StationBuilding> BuildingRows = [];
            public readonly List<StationPlatform> PlatformRows = [];
            public readonly List<StationPassage> Passages = [];
            public int NextStationName = 1, NextPlatformName = 1;
        }

        // Stations and platforms (ExAV Station, ThinPlatform, FatPlatform, PassagewayRail). Their IDs are
        // allocated here; listeners are attached once the city's owners exist (City).
        private StationPart Stations(RailwayPart railway)
        {
            var part = new StationPart();
            if (w.Stations.Count == 0 && w.Platforms.Count == 0 && !w.Traffic.Any(t => t.Rail?.Kind == LegacyRailKind.Passageway)) return part;
            var profile = this.profile.Stations ?? throw new ArgumentException("the profile binds no stations");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in w.Stations)
            {
                var d = definitions.Station(Resolve(s.Contribution!)) ?? throw new ArgumentException($"station {s.Contribution} has no port binding");
                var id = Allocate(s.SourceId);
                part.Buildings[s.SourceId] = id;
                var p = L(s.BaseLocation);
                part.Entities.Add(new(id, 0, d.Reference, p, d.Footprint, true, false, 0));
                // Station.clockHandlerHourJust/DayJust (stable) or clockHandlerHour/Day (0.4 phase): the port's
                // station/{id}/hour and /day, which run on the hour and at midnight.
                var hour = StationTimer(s.SourceId, s.HourJustHandle ?? s.HourHandle, ["clockHandlerHourJust", "clockHandlerHour"], $"station/{id}/hour", 60);
                var day = StationTimer(s.SourceId, s.DayJustHandle ?? s.DayHandle, ["clockHandlerDayJust", "clockHandlerDay"], $"station/{id}/day", 1440);
                if ((hour is null) != (day is null))
                {
                    hour ??= Register($"station/{id}/hour", now + 60 - now % 60, 60, s.SourceId, "the station had only its daily timer");
                    day ??= Register($"station/{id}/day", now + 1440 - now % 1440, 1440, s.SourceId, "the station had only its hourly timer");
                }
                part.BuildingRows.Add(new(id, 0, d.Reference, p, Name(s.Name, s.SourceId, names, ref part.NextStationName, "ST"), [],
                    new(s.GonePassengers, s.AccumulatedLoadedPassengers, s.AccumulatedUnloadedPassengers),
                    Log(s.Import), Log(s.Export), Log(s.Trains), hour, day));
            }
            var platformIds = new Dictionary<int, long>();
            foreach (var p in w.Platforms) platformIds[p.SourceId] = Allocate(p.SourceId);
            var lanes = w.Traffic.Where(t => t.Rail is { Kind: LegacyRailKind.PlatformLane }).ToLookup(t => t.Rail!.PlatformId!.Value);
            foreach (var p in w.Platforms)
            {
                var id = platformIds[p.SourceId];
                var direction = new Heading(p.Direction.Index);
                var kind = p.Kind == LegacyPlatformKind.Thin ? PlatformKind.Thin : PlatformKind.Wide;
                var bell = definitions.BellDefinition(Resolve(p.BellContribution ?? LegacyContributionResolver.DefaultBellId, bell: true))
                    ?? throw new ArgumentException($"platform {p.SourceId}: no departure bell binds (not even the default)");
                long? host = p.HostId is { } h ? part.Buildings.TryGetValue(h, out var b) ? b : platformIds[h] : null;
                var roof = kind == PlatformKind.Thin && ThinHasRoof(p);
                var shell = new StationPlatform(id, 0, kind, L(p.Location), direction, p.Length, "", roof, true, false, bell.Reference, host, [], []);
                var yards = new List<PlatformYard>();
                var hasLane1 = false;
                foreach (var t in lanes[p.SourceId])
                {
                    var r = t.Rail!;
                    var index = r.LaneIndex ?? throw new ArgumentException($"lane {r.SourceId} has no index");
                    var location = L(t.Location);
                    var lane = kind == PlatformKind.Thin ? 0 : Simulation.StationGraph.YardLocation(shell, 0, index) == location ? 0
                        : Simulation.StationGraph.YardLocation(shell, 1, index) == location ? 1 : throw new ArgumentException($"lane {r.SourceId} at {t.Location} is beside neither side of platform {p.SourceId}");
                    hasLane1 |= lane == 1;
                    var outlook = r.Outlook switch
                    {
                        LegacyPlatformOutlook.Stair => new PlatformOutlook(PlatformOutlookKind.Stair, Upward: r.StairUpward ?? false),
                        LegacyPlatformOutlook.Passageway => new PlatformOutlook(PlatformOutlookKind.Passage, Material(r.PassagewayRailType), r.PassagewayHasBridge ?? false),
                        _ => new PlatformOutlook(),
                    };
                    yards.Add(new(railway.Owners[r.SourceId], location, lane, index,
                        kind == PlatformKind.Thin && roof && index >= p.Length / 4 && index < p.Length - p.Length / 4, outlook));
                }
                var hasLane0 = kind == PlatformKind.Thin || yards.Any(y => y.Lane == 0);
                var dayTimer = Repeated(p.RepeatHandle, $"platform/{id}/day", 1440)
                    ?? TimersOf(p.SourceId, "onClockPerDay").Select(t => RepeatedById(t.SourceId, $"platform/{id}/day", 1440)).FirstOrDefault(a => a is not null);
                part.PlatformRows.Add(shell with { Name = Name(p.Name, p.SourceId, names, ref part.NextPlatformName, "Platform"), Lane0 = hasLane0, Lane1 = hasLane1,
                    Yards = [.. yards.OrderBy(y => y.Lane).ThenBy(y => y.Index)], DayTimer = dayTimer });
                if (kind == PlatformKind.Wide)
                {
                    var art = profile.Recipe(StationArtKind.WideCenter, direction.Index / 2 % 2);
                    var members = Enumerable.Range(0, p.Length).Select(i => { var q = Simulation.StationGraph.CenterLocation(shell, i); return new VoxelMember(new(q.X - shell.Location.X, q.Y - shell.Location.Y, 0), false); });
                    part.Entities.Add(new(id, 0, art.Reference, shell.Location, new(members), true, false, 0));
                }
            }
            // Host trees: children in source order (ExAV PlatformHost keeps no other order).
            var children = part.PlatformRows.Where(p => p.HostId is not null).ToLookup(p => p.HostId!.Value, p => p.Id);
            for (var i = 0; i < part.BuildingRows.Count; i++) part.BuildingRows[i] = part.BuildingRows[i] with { Children = [.. children[part.BuildingRows[i].Id]] };
            for (var i = 0; i < part.PlatformRows.Count; i++) part.PlatformRows[i] = part.PlatformRows[i] with { Children = [.. children[part.PlatformRows[i].Id]] };
            foreach (var t in w.Traffic.Where(t => t.Rail is { Kind: LegacyRailKind.Passageway }))
            {
                var r = t.Rail!;
                part.Passages.Add(new(railway.Owners[r.SourceId], L(t.Location), new(NormalRailPatterns.Ports[r.Pattern.Id].A), Material(r.PassagewayRailType)));
            }
            return part;
        }

        // PassagewayRail's type picks one of the three passage materials (concrete, brown, green).
        private static PassageMaterial Material(int? type) => type is >= 0 and <= 2 ? (PassageMaterial)type.Value : PassageMaterial.Concrete;

        private static StationTransportLog Log(LegacyTransportLog l) => new(Math.Max(0, l.Today), Math.Max(0, l.Yesterday),
            double.IsFinite(l.ThisWeek) && l.ThisWeek > 0 ? l.ThisWeek : 0, double.IsFinite(l.LastWeekPerDay) && l.LastWeekPerDay > 0 ? l.LastWeekPerDay : 0);

        // The port refuses blank, control-character and over-long names; ExAV accepted any string. Such a
        // name takes the port's default ("ST n", "Platform n"), as a station built in the port would.
        private string Name(string name, int sourceId, HashSet<string> used, ref int next, string prefix)
        {
            if (!string.IsNullOrWhiteSpace(name) && name.Length <= 128 && !name.Any(char.IsControl)) return name;
            var replacement = prefix == "ST" ? "ST" + next.ToString(CultureInfo.InvariantCulture).PadLeft(2) : $"{prefix} {next.ToString(CultureInfo.InvariantCulture)}";
            next++;
            Note(LegacyPortNoteKind.UnrepresentedState, sourceId, null, $"name \"{name}\" is not a valid port name; renamed \"{replacement}\"");
            return replacement;
        }

        /// <summary>A station's hour or day timer. The port runs them aligned (on the hour, at midnight); a 0.4
        /// station keeps its old phase in ExAV (SAVE-004-STATIONS), so its next run moves to the boundary.</summary>
        private ScheduledAction? StationTimer(int station, LegacyTimerHandle? handle, string[] methods, string handler, long interval)
        {
            var timer = handle is { } h && repeated.TryGetValue(h.RepeatedTimerId, out var t) ? t
                : methods.SelectMany(m => TimersOf(station, m)).FirstOrDefault();
            if (timer is null || !repeatedEntries.TryGetValue(timer.SourceId, out var entry)) return null;
            // Extra registrations of the same handler (ExAV re-registered on load) are derived timers.
            consumed.Add(entry.SourceId);
            var due = entry.Due.Minutes;
            if (due % interval != 0)
            {
                var aligned = due - due % interval + interval;
                while (aligned - interval > now) aligned -= interval;
                Note(LegacyPortNoteKind.RealignedTimer, entry.SourceId, null, $"{handler} due {due} → {aligned} (the port's {interval}-minute boundary)");
                due = aligned;
            }
            var action = new ScheduledAction(entry.InsertionId, entry.InsertionId, due, handler, interval);
            pending.Add(action);
            return action;
        }
    }
}
