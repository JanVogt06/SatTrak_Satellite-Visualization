using System;
using System.Collections.Generic;
using System.Text;

[Serializable]
public class LocationEntry
{
    public string name;
    public string germanName;
    public string englishName;
    public string germanRegion;
    public string englishRegion;
    public string searchKey;
    public double lat;
    public double lon;
    public double elevation;
    public int population;

    public string DisplayName(bool german) => german ? germanName : englishName;

    public string Region(bool german) => german ? germanRegion : englishRegion;
}

public static class CityDatabase
{
    private const int Magic = 'S' | ('C' << 8) | ('T' << 16) | ('Y' << 24);
    private const int SupportedVersion = 2;

    public static List<LocationEntry> Read(byte[] data)
    {
        if (data == null || data.Length < 16)
            throw new InvalidOperationException("city database is empty or truncated");

        if (BitConverter.ToInt32(data, 0) != Magic)
            throw new InvalidOperationException("city database has an unexpected header");

        int version = BitConverter.ToInt32(data, 4);
        if (version != SupportedVersion)
            throw new InvalidOperationException($"city database version {version} is not supported");

        int cursor = 8;
        int regionCount = ReadCount(data, ref cursor);
        var germanRegions = new string[regionCount];
        var englishRegions = new string[regionCount];
        for (int i = 0; i < regionCount; i++)
        {
            germanRegions[i] = ReadString(data, ref cursor);
            englishRegions[i] = ReadString(data, ref cursor);
        }

        int count = ReadCount(data, ref cursor);
        int lat = cursor;
        int lon = lat + count * 4;
        int population = lon + count * 4;
        int elevation = population + count * 4;
        int region = elevation + count * 2;
        cursor = region + count * 4;

        if (cursor > data.Length)
            throw new InvalidOperationException("city database is shorter than its header claims");

        var entries = new List<LocationEntry>(count);
        for (int i = 0; i < count; i++)
        {
            int regionIndex = BitConverter.ToInt32(data, region + i * 4);
            string name = ReadString(data, ref cursor);
            string german = ReadString(data, ref cursor);
            string english = ReadString(data, ref cursor);

            entries.Add(new LocationEntry
            {
                name = name,
                germanName = german.Length > 0 ? german : name,
                englishName = english.Length > 0 ? english : name,
                germanRegion = germanRegions[regionIndex],
                englishRegion = englishRegions[regionIndex],
                searchKey = ReadString(data, ref cursor),
                lat = BitConverter.ToSingle(data, lat + i * 4),
                lon = BitConverter.ToSingle(data, lon + i * 4),
                elevation = BitConverter.ToInt16(data, elevation + i * 2),
                population = BitConverter.ToInt32(data, population + i * 4)
            });
        }

        return entries;
    }

    private static int ReadCount(byte[] data, ref int cursor)
    {
        int count = BitConverter.ToInt32(data, cursor);
        cursor += 4;
        if (count < 0)
            throw new InvalidOperationException("city database reports a negative count");
        return count;
    }

    private static string ReadString(byte[] data, ref int cursor)
    {
        if (cursor + 2 > data.Length)
            throw new InvalidOperationException("city database is truncated");

        int length = BitConverter.ToUInt16(data, cursor);
        cursor += 2;
        if (cursor + length > data.Length)
            throw new InvalidOperationException("city database is truncated");

        string text = length == 0 ? string.Empty : Encoding.UTF8.GetString(data, cursor, length);
        cursor += length;
        return text;
    }
}
