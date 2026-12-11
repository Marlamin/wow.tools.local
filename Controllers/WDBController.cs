using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using wow.tools.local.Services;
using wow.tools.local.Utils;
using WoWFormatLib.FileReaders;

namespace wow.tools.local.Controllers
{

    [Route("wdb/")]
    [ApiController]
    public class WDBController : Controller
    {
        [Route("creatures")]
        [HttpGet]
        public DataTablesResult CreatureTable(int draw, int start, int length)
        {
            var totalCount = SQLiteDB.GetCreatureCount();
            var result = new DataTablesResult()
            {
                draw = draw,
                recordsTotal = totalCount,
                recordsFiltered = totalCount,
                data = []
            };

            var results = SQLiteDB.GetCreatureNames(start, length, Request.Query.TryGetValue("search[value]", out var search) ? search! : "");

            if (length == -1)
            {
                start = 0;
                length = results.Count;
            }

            foreach (var res in results)
            {
                result.data.Add(
                    [
                        res.Key.ToString(), // ID
                        res.Value, // Filename 
                    ]);
            }

            return result;
        }

        public string GetTitleByType(string type)
        {
            switch (type)
            {
                case "creature":
                    return "Name[0]";
                case "quest":
                    return "LogTitle";
                default:
                    throw new Exception("Unknown type: " + type);
            }
        }

        [Route("cacheTable")]
        public DataTablesResult CacheTable(string type, int draw, int start, int length)
        {
            var result = new DataTablesResult()
            {
                draw = draw,
                data = []
            };

            if (SettingsManager.ReadOnly)
                return result;

            if (string.IsNullOrEmpty(SettingsManager.WoWFolder) || !Directory.Exists(SettingsManager.WoWFolder))
                return result;

            var wdbPath = Path.Combine(SettingsManager.WoWFolder, CASC.FlavorFolder, "Cache", "WDB", "enUS", type + "cache.wdb");
            if (!System.IO.File.Exists(wdbPath))
                return result;

            var wdbData = WDBReader.Read(wdbPath, CASC.BuildName);

            result.recordsTotal = wdbData.entries.Count;

            var results = wdbData.entries;
            var fieldName = GetTitleByType(type);

            if (Request.Query.TryGetValue("search[value]", out var searchString))
            {
              
                if (int.TryParse(searchString, out var intValue))
                {
                    results = results.Where(x => x.Key == intValue).ToDictionary(x => x.Key, x => x.Value);
                }
                else
                {
                    results = results.Where(x => x.Value.ContainsKey(fieldName) && x.Value[fieldName].Contains(searchString!, StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value);
                }
            }

            if (length == -1)
            {
                start = 0;
                length = 25;
            }

            result.recordsFiltered = results.Count;

            results = results.OrderBy(x => x.Key).Skip(start).Take(length).ToDictionary(x => x.Key, x => x.Value);

            foreach (var res in results)
            {
                result.data.Add(
                [
                    res.Key.ToString(),
                    res.Value[fieldName],
                ]);
            }

            return result;
        }

        [Route("export")]
        public string Export(string type)
        {
            if (string.IsNullOrEmpty(SettingsManager.WoWFolder) || !Directory.Exists(SettingsManager.WoWFolder))
                return "";

            var wdbPath = Path.Combine(SettingsManager.WoWFolder, CASC.FlavorFolder, "Cache", "WDB", "enUS", type + "cache.wdb");
            if (!System.IO.File.Exists(wdbPath))
                return "";

            var wdbData = WDBReader.Read(wdbPath, CASC.BuildName);

            var results = wdbData.entries;
            var fieldName = GetTitleByType(type);
            var entries = new Dictionary<uint, string>();

            foreach(var result in results)
            {
                entries.Add(result.Key, EscapeCSVString(result.Value[fieldName]));
            }

            return string.Join("\n", entries.OrderBy(x => x.Key).Select(x => x.Key + "," + x.Value));
        }

        private static string EscapeCSVString(string input)
        {
            if (input.Contains(',') || input.Contains('"') || input.Contains('\n'))
            {
                input = input.Replace("\"", "\"\"");
                return "\"" + input + "\"";
            }
            else
            {
                return input;
            }
        }

        [Route("cacheDetails")]
        [HttpGet]
        public string CacheDetail(string type, int id)
        {
            if (SettingsManager.ReadOnly)
                return "";

            if (string.IsNullOrEmpty(SettingsManager.WoWFolder) || !Directory.Exists(SettingsManager.WoWFolder))
                return "";

            var wdbPath = Path.Combine(SettingsManager.WoWFolder, CASC.FlavorFolder, "Cache", "WDB", "enUS", type + "cache.wdb");
            if (!System.IO.File.Exists(wdbPath))
                return "";

            var wdbData = WDBReader.Read(wdbPath, CASC.BuildName);

            if (id == 0)
                return JsonSerializer.Serialize(wdbData.entries, WTLJsonSettings.Options);
            else
                return JsonSerializer.Serialize(wdbData.entries.Where(x => x.Key == id), WTLJsonSettings.Options);
        }


        [Route("creature")]
        [HttpGet]
        public string Creature(int id = 0, string format = "json")
        {
            if (SettingsManager.ReadOnly)
                return "";

            if (string.IsNullOrEmpty(SettingsManager.WoWFolder) || !Directory.Exists(SettingsManager.WoWFolder))
                return "";

            var wdbPath = Path.Combine(SettingsManager.WoWFolder, CASC.FlavorFolder, "Cache", "WDB", "enUS", "creaturecache.wdb");
            var creatureWDB = WDBReader.Read(wdbPath, CASC.BuildName);

            if (format == "json")
            {
                if (id == 0)
                    return JsonSerializer.Serialize(creatureWDB.entries, WTLJsonSettings.Options);
                else
                    return JsonSerializer.Serialize(creatureWDB.entries.Where(x => x.Key == id), WTLJsonSettings.Options);
            }
            else
            {
                var entries = creatureWDB.entries;
                if (id != 0)
                    entries = entries.Where(x => x.Key == id).ToDictionary(x => x.Key, x => x.Value);

                var tsv = "";
                foreach (var entry in entries.OrderBy(x => x.Key))
                {
                    tsv += entry.Key + "\t" + entry.Value["Name[0]"] + "\n";
                }
                return tsv;
            }

        }
    }
}
