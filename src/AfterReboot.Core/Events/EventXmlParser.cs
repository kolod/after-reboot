using System.Globalization;
using System.Xml.Linq;

namespace AfterReboot.Core.Events;

/// <summary>Converts the XML rendering of an event record (<c>EventRecord.ToXml()</c>) into a <see cref="LogEvent"/>.</summary>
public static class EventXmlParser
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    public static LogEvent Parse(string xml, string? message = null)
    {
        var root = XElement.Parse(xml);
        var system = root.Element(Ns + "System") ?? throw new FormatException("The event has no System element.");

        var provider = system.Element(Ns + "Provider")?.Attribute("Name")?.Value ?? "";
        var id = int.Parse(system.Element(Ns + "EventID")?.Value ?? "0", CultureInfo.InvariantCulture);
        var level = int.TryParse(system.Element(Ns + "Level")?.Value, CultureInfo.InvariantCulture, out var l) ? l : 4;
        var channel = system.Element(Ns + "Channel")?.Value ?? "";
        var timeText = system.Element(Ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
        var time = timeText is null
            ? DateTime.MinValue
            : DateTime.Parse(timeText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var values = new List<string>();
        string? binary = null;

        if (root.Element(Ns + "EventData") is { } eventData)
        {
            foreach (var item in eventData.Elements())
            {
                if (item.Name.LocalName == "Binary")
                {
                    binary = item.Value.Trim();
                    continue;
                }

                var value = item.Value;
                values.Add(value);
                if (item.Attribute("Name")?.Value is { Length: > 0 } name)
                {
                    data[name] = value;
                }
            }
        }
        else if (root.Element(Ns + "UserData")?.Elements().FirstOrDefault() is { } userData)
        {
            // UserData wraps the values in a provider-specific element: <UserData><Something><Field>…</Field></Something></UserData>.
            foreach (var item in userData.Elements())
            {
                values.Add(item.Value);
                data[item.Name.LocalName] = item.Value;
            }
        }

        return new LogEvent(channel, provider, id, time, level, data, values, binary, message);
    }
}
