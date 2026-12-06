using System.Text.Json;
using System.Globalization;

try
{
    if (args.Length != 1)
        throw new ArgumentException("Pass one path to a JSON input file, such as sample.json.");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    Console.WriteLine(JsonSerializer.Serialize(
        Analyze(data.RootElement),
        new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input)
{
    var byId = new Dictionary<string, Hold>(StringComparer.Ordinal);
    var occupied = new Dictionary<string, string>(StringComparer.Ordinal);
    var findings = new List<object>();
    DateTimeOffset? previous = null;
    int events = 0;
    int confirmed = 0;
    int released = 0;
    int expiredConfirmations = 0;

    foreach (JsonElement item in input.GetProperty("events").EnumerateArray())
    {
        events++;
        string action = RequiredText(item, "action");
        string seat = RequiredText(item, "seat");
        string id = RequiredText(item, "holdId");
        DateTimeOffset at = ReadTimestamp(item, "at");
        if (previous is not null && at < previous)
            throw new ArgumentException($"Event {events} predates the preceding event.");
        previous = at;

        if (action == "hold")
        {
            DateTimeOffset expiresAt = ReadTimestamp(item, "expiresAt");
            if (expiresAt <= at)
                throw new ArgumentException($"Event {events} must set expiresAt after at.");
            if (byId.ContainsKey(id))
                throw new ArgumentException($"Event {events} reuses hold ID {id}.");

            string state = "pending";
            if (occupied.TryGetValue(seat, out string? priorId))
            {
                Hold prior = byId[priorId];
                if (prior.State == "confirmed" || prior.ExpiresAt > at)
                {
                    state = "rejected";
                    findings.Add(new { Event = events, Seat = seat, HoldId = id, Code = "seat_unavailable" });
                }
            }
            byId[id] = new Hold(seat, expiresAt, state);
            if (state == "pending")
                occupied[seat] = id;
            continue;
        }

        if (action is not ("confirm" or "release"))
            throw new ArgumentException($"Event {events} has unknown action {action}.");
        if (!byId.TryGetValue(id, out Hold? hold) || hold.Seat != seat)
        {
            findings.Add(new { Event = events, Seat = seat, HoldId = id, Code = "unknown_hold" });
        }
        else if (hold.State == "pending" && at >= hold.ExpiresAt)
        {
            string code = action == "confirm" ? "confirmation_after_expiry" : "release_after_expiry";
            if (action == "confirm")
                expiredConfirmations++;
            findings.Add(new { Event = events, Seat = seat, HoldId = id, Code = code, AtUtc = at, ExpiresAtUtc = hold.ExpiresAt });
        }
        else if (hold.State != "pending")
        {
            findings.Add(new { Event = events, Seat = seat, HoldId = id, Code = $"hold_{hold.State}" });
        }
        else if (action == "confirm")
        {
            byId[id] = hold with { State = "confirmed" };
            confirmed++;
        }
        else
        {
            byId[id] = hold with { State = "released" };
            occupied.Remove(seat);
            released++;
        }
    }

    return new { Events = events, Confirmed = confirmed, Released = released, ExpiredConfirmations = expiredConfirmations, Findings = findings };
}

static DateTimeOffset ReadTimestamp(JsonElement item, string property)
{
    string value = RequiredText(item, property);
    string[] formats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:sszzz"];
    if (value.EndsWith('Z'))
        value = value[..^1] + "+00:00";
    if (!DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        throw new ArgumentException($"{property} must be an ISO 8601 timestamp with seconds and a UTC offset.");
    return time.ToUniversalTime();
}

record Hold(string Seat, DateTimeOffset ExpiresAt, string State);
