using DBCD.Providers;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using wow.tools.local.Managers;
using wow.tools.local.Providers;
using wow.tools.local.Services;
using wow.tools.local.Utils;
using WoWFormatLib.FileReaders;
using WoWNamingLib;
using WoWNamingLib.Namers;

namespace wow.tools.local.Controllers
{
    [Route("naming/")]
    [ApiController]
    public class NamingController : Controller
    {
        private readonly DBCManager? dbcManager;

        public NamingController(IDBCManager dbcManager, IDBDProvider dbdProvider, IDBCProvider dbcProvider)
        {
            if (SettingsManager.ReadOnly)
                return;

            this.dbcManager = (DBCManager)dbcManager;

            if (!Namer.isInitialized || Namer.build != CASC.BuildName)
            {
                Namer.wowDir = SettingsManager.WoWFolder;
                Namer.localProduct = SettingsManager.WoWProduct;
                Namer.build = CASC.BuildName;
                Namer.cacheDir = "caches";
                Namer.battleNetClientID = SettingsManager.BnetClientID;
                Namer.battleNetClientSecret = SettingsManager.BnetClientSecret;

                if (((DBDProvider)dbdProvider).isUsingBDBD)
                    Namer.SetProviders(dbcProvider, DBDProvider.GetBDBDStream());
                else
                    Namer.SetProviders(dbcProvider, dbdProvider);

                if (HotfixManager.hotfixReaders.Count == 0)
                    HotfixManager.LoadCaches().Wait();

                Namer.SetHotfixes(HotfixManager.hotfixReaders);

                var availabileFDIDs = CASC.AvailableFDIDs.ToList();
                if (CASC.IsTACTSharpInit)
                    Namer.SetTACT(ref CASC.buildInstance!, ref availabileFDIDs);

                Namer.SetGetExpansionFunction(SQLiteDB.GetFirstVersionNumberByFileDataID);
                Namer.SetSetCreatureNameForFDIDFunction(SQLiteDB.SetCreatureNameForFDID);
                Namer.SetGetCreatureNameByDisplayIDFunction(SQLiteDB.GetCreatureNameByDisplayID);
                Namer.SetGetTypeForFDIDFunction(Listfile.GetTypeForFDID);
                Namer.MergeLookups(Listfile.LookupMap);

                // We need to read the listfile again here for now because the WTL listfile is unaware of files not in the build.
                InitListfile();
            }
        }

        static void InitListfile()
        {
            var FullListfile = new Dictionary<int, string>();
            foreach (var line in Listfile.GetLines())
            {
                if (string.IsNullOrEmpty(line))
                    continue;

                var splitLine = line.Split(";");
                var fdid = int.Parse(splitLine[0]);

                FullListfile.Add(fdid, splitLine[1]);
            }

            foreach (var entry in Listfile.Types)
            {
                if (FullListfile.ContainsKey(entry.Key))
                    continue;

                if (entry.Value == "m2" || entry.Value == "wmo")
                {
                    FullListfile.Add(entry.Key, "models/" + entry.Key + "." + entry.Value);
                }
                //else
                //{
                //    FullListfile.Add(entry.Key, "unknown_unk_exp/" + entry.Key + "." + entry.Value);
                //}
            }

            Namer.SetInitialListfile(ref FullListfile);
        }


        [HttpGet]
        [Route("ssDebug")]
        public string SSDebug(uint pid)
        {
            if (SettingsManager.ReadOnly)
                return "";

            return Namer.GetSceneScriptDebug(pid);
        }

        [HttpGet]
        [Route("ssCompileDebug")]
        public string SSCompileDebug(uint pid)
        {
            if (SettingsManager.ReadOnly)
                return "";

            var compiledPackage = Namer.GetSceneScriptCompiledDebug(pid);
            return JsonSerializer.Serialize(compiledPackage, WTLJsonSettings.Options);
        }

        [HttpGet]
        [Route("checkM2Consistency")]
        public string CheckM2Consistency()
        {
            Namer.CheckM2Consistency();
            return "";
        }

        [HttpGet]
        [Route("singleFile")]
        public string SingleFile(int id, string name)
        {
            if (SettingsManager.ReadOnly)
                return "";

            bool isPlaceholderNameM2 = name.ToLower().EndsWith(".m2") && (
                    name.StartsWith("models") ||
                    name.StartsWith("unkmaps") ||
                    name.Contains("autogen-names") ||
                    name.Contains(id.ToString()) ||
                    name.Contains("unk_exp") ||
                    name.Contains("tileset/unused")); // bug: name never empty or null here
            bool isPlaceholderName = string.IsNullOrEmpty(name) || isPlaceholderNameM2;

            Listfile.ManualNameOverride(id, name, isPlaceholderName);

            Namer.placeholderNames.Remove(id);
            Namer.ForceRename.Add((uint)id);
            Namer.AddNewFile((uint)id, name, true, true);

            if (name.ToLower().EndsWith(".m2"))
            {
                Namer.NameM2s([(uint)id], false);
                Namer.NameCreatureDisplayInfo((uint)id);
            }
            else if (name.ToLower().EndsWith(".wmo"))
            {
                Namer.NameWMO((uint)id);
            }

            return string.Join('\n', Namer.GetNewFiles().OrderBy(x => x.Key).Select(x => x.Key + ";" + x.Value));
        }

        [HttpGet]
        [Route("massPHNaming")]
        public string MassPlaceholderNaming(string search, string namePattern)
        {
            if (SettingsManager.ReadOnly)
                return "";

            var results = Listfile.DoSearch(Listfile.NameMap, search).Where(x => Listfile.PlaceholderFiles.Contains(x.Key)).ToList();
            foreach (var result in results)
            {
                if (namePattern.Contains("{xp}"))
                {
                    var addedInXP = SQLiteDB.GetFirstVersionByFileDataID(result.Key);
                    if (string.IsNullOrEmpty(addedInXP))
                        addedInXP = "12";
                    else
                        addedInXP = addedInXP.Split(".")[0];

                    _ = SingleFile(result.Key, namePattern.Replace("{id}", result.Key.ToString()).Replace("{xp}", addedInXP)) + "\n";
                }
                else
                {
                    _ = SingleFile(result.Key, namePattern.Replace("{id}", result.Key.ToString())) + "\n";
                }
            }

            Namer.NameByContentHashes(CASC.GetCKeyDict(), [], Namer.GetNewFiles().OrderBy(x => x.Key).Select(x => x.Key).ToList());

            return string.Join('\n', Namer.GetNewFiles().OrderBy(x => x.Key).Select(x => x.Key + ";" + x.Value));
        }

        [HttpGet]
        [Route("singleVO")]
        public string SingleVO(int id, string name)
        {
            if (SettingsManager.ReadOnly)
                return "";

            var result = Namer.NameSingleVO(id, name);

            if (!string.IsNullOrWhiteSpace(result))
                Listfile.ManualNameOverride(id, result, false);

            return result;
        }

        [HttpGet]
        [Route("clear")]
        public void Clear()
        {
            if (SettingsManager.ReadOnly)
                return;

            Namer.ClearNewFiles();
            InitListfile();
        }

        [HttpGet]
        [Route("getNewFiles")]
        public string GetNewFiles()
        {
            return string.Join('\n', Namer.GetNewFiles().OrderBy(x => x.Key).Select(x => x.Key + ";" + x.Value));
        }

        [HttpPost]
        [Route("start")]
        public async Task<string> Start()
        {
            if (SettingsManager.ReadOnly)
                return "";

            var form = Request.Form;

            var checkboxes = form["namers"];
            var overrideVO = form.ContainsKey("overrideVO") && form["overrideVO"] == "on";
            Namer.AllowCaseRenames = form.ContainsKey("allowCaseRenames") && form["allowCaseRenames"] == "on";
            Namer.SkipAPIRequests = form.ContainsKey("skipAPIRequests") && form["skipAPIRequests"] == "on";

            var namerOrder = new List<string> { "DB2", "Map", "PlayerHousing", "WMO", "M2", "M3", "Anima", "BakedNPC", "CharCust", "Collectables", "ColorGrading", "CDI", "Emotes", "FSE", "GDI", "Interface", "Movies", "ItemTex", "Music", "SpellTex", "TerrainCubeMaps", "Decals", "VO", "SoundKits", "WWF", "Install", "ContentHashes" };
            checkboxes = checkboxes.OrderBy(x => namerOrder.IndexOf(x!)).ToArray();

            var buildMap = new Dictionary<uint, string>();
            foreach (var version in ManifestManager.GetManifestVersions())
            {
                var splitFilename = version.Split('.');
                if (splitFilename.Length != 4)
                    continue;

                buildMap.Add(uint.Parse(splitFilename[3]), version);
            }

            foreach (var selectedNamer in checkboxes)
            {
                Console.WriteLine("Naming " + selectedNamer);
                switch (selectedNamer)
                {
                    case "Anima":
                        Namer.NameAnima();
                        break;
                    case "BakedNPC":
                        Namer.NameBakedNPC();
                        break;
                    case "CharCust":
                        Namer.NameCharCust();
                        break;
                    case "Collectables":
                        Namer.NameCollectable();
                        break;
                    case "ColorGrading":
                        Namer.NameColorGrading();
                        break;
                    case "CDI":
                        Namer.NameCreatureDisplayInfo();
                        break;
                    case "DB2":
                        Namer.NameDBFilesClient(SettingsManager.DefinitionDir);
                        break;
                    case "Emotes":
                        Namer.NameEmotes();
                        break;
                    case "FSE":
                        Namer.NameFullScreenEffect();
                        break;
                    case "GDI": // Not NOD
                        Namer.NameGODisplayInfo();
                        break;
                    case "Install":
                        Namer.NameInstall(CASC.GetCKeyDict(), CASC.InstallEntries.Select(x => (x.md5, x.name)).ToList());
                        break;
                    case "Interface":
                        Namer.NameInterface();
                        break;
                    case "ItemTex":
                        Namer.NameItemTexture();
                        break;
                    case "M2":
                        var goDIDToFDID = new Dictionary<uint, uint>();
                        var goDisplayInfoDB = dbcManager!.GetOrLoad("GameObjectDisplayInfo", CASC.BuildName, true).Result;
                        foreach (var goDisplayInfo in goDisplayInfoDB.Values)
                        {
                            goDIDToFDID.Add(uint.Parse(goDisplayInfo["ID"].ToString()!), uint.Parse(goDisplayInfo["FileDataID"].ToString()!));
                        }

                        var goNames = new Dictionary<uint, string>();

                        if (!string.IsNullOrWhiteSpace(SettingsManager.WoWFolder))
                        {
                            foreach (var gobjectCacheFile in Directory.GetFiles(SettingsManager.WoWFolder, "gameobjectcache.wdb", SearchOption.AllDirectories))
                            {
                                var flavorDir = new DirectoryInfo(gobjectCacheFile).Parent!.Parent!.Parent!.Parent!.Name;

                                // Don't bother with Classic or non-Flavor directories
                                if (flavorDir.Contains("classic") || !flavorDir.StartsWith('_'))
                                    continue;

                                // Skip if we don't have a build for this flavor
                                if (!CASC.AvailableBuilds.Where(x => x.Folder == flavorDir).Any())
                                    continue;

                                var productVersionByFlavor = CASC.AvailableBuilds.Where(x => x.Folder == flavorDir).First().Version;

                                if (productVersionByFlavor == null)
                                    continue;

                                Console.WriteLine("Loading " + gobjectCacheFile + " for " + productVersionByFlavor);

                                var gobjectCache = WDBReader.Read(gobjectCacheFile, productVersionByFlavor);
                                foreach (var entry in gobjectCache.entries)
                                {
                                    if (entry.Value.TryGetValue("GameObjectDisplayID", out var displayID))
                                    {
                                        var displayIDButInt = uint.Parse(displayID);
                                        if (entry.Value.TryGetValue("Name[0]", out var name) && !name.Contains(' ') && (name.Length >= 2 && int.TryParse(name.AsSpan(0, 2), out _)))
                                        {
                                            goNames.TryAdd(displayIDButInt, name);
                                        }
                                    }
                                }
                            }
                        }

                        if (Directory.Exists("caches"))
                        {
                            foreach (var gobjectCacheFile in Directory.GetFiles("caches", "gameobjectcache*", SearchOption.AllDirectories))
                            {
                                uint build = 0;

                                using (var ms = new ReadOnlyMemoryStream(System.IO.File.ReadAllBytes(gobjectCacheFile)))
                                using (var bin = new BinaryReader(ms))
                                {
                                    bin.ReadUInt32();
                                    build = bin.ReadUInt32();
                                }

                                if (buildMap.TryGetValue(build, out var buildName))
                                {
                                    Console.WriteLine("Loading " + gobjectCacheFile + " for " + buildName);
                                    var gobjectCache = WDBReader.Read(gobjectCacheFile, buildName);
                                    foreach (var entry in gobjectCache.entries)
                                    {

                                        if (entry.Value.TryGetValue("GameObjectDisplayID", out var displayID))
                                        {
                                            var displayIDButInt = uint.Parse(displayID);
                                            if (entry.Value.TryGetValue("Name[0]", out var name) && !name.Contains(' ') && (name.Length >= 2 && int.TryParse(name.AsSpan(0, 2), out _)))
                                            {
                                                goNames.TryAdd(displayIDButInt, name);
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    Console.WriteLine("No full build name found for build " + build);
                                }
                            }
                        }

                        var fdidToObjectName = new Dictionary<uint, string>();
                        foreach (var goName in goNames)
                        {
                            if (goDIDToFDID.TryGetValue(goName.Key, out var fdid))
                            {
                                var currentName = Path.GetFileNameWithoutExtension(Namer.IDToNameLookup[(int)fdid]);
                                if (currentName != goName.Value)
                                {
                                    Console.WriteLine("FDID " + fdid + " current name: " + currentName + ", official name '" + goName.Value + "'");
                                    fdidToObjectName.Add(fdid, goName.Value);
                                }
                            }
                            else
                            {
                                Console.WriteLine("GoDisplayID " + goName.Key + " with name '" + goName.Value + "' is not known in GameObjectDisplayInfo.db2, skipping..");
                            }
                        }

                        Namer.NameM2s([], true, fdidToObjectName);
                        break;
                    case "M3":
                        var m3s = Listfile.TypeMap.TryGetValue("m3", out HashSet<int>? m3sSet) ? m3sSet.ToList() : new List<int>();
                        Namer.NameM3s(m3s, true);
                        break;
                    case "Map":
                        var unnamedDATs = Listfile.TypeMap.TryGetValue("dat", out HashSet<int>? datsSet) ? datsSet.Where(x => !Namer.IDToNameLookup.ContainsKey(x)).ToList() : new List<int>();
                        Namer.NameDAT(unnamedDATs);

                        var unnamedADTs = Listfile.TypeMap.TryGetValue("adt", out HashSet<int>? adtsSet) ? adtsSet.Where(x => !Namer.IDToNameLookup.ContainsKey(x)).ToList() : new List<int>();
                        Namer.NameMap(unnamedADTs);
                        break;
                    case "Movies":
                        Namer.NameMovies();
                        break;
                    case "Music":
                        Namer.NameMusic();
                        break;
                    case "PlayerHousing":
                        Namer.NamePlayerHousing();
                        break;
                    case "SoundKits":
                        Namer.NameSound();
                        break;
                    case "SpellTex":
                        Namer.NameSpellTextures();
                        break;
                    case "TerrainCubeMaps":
                        Namer.NameTerrainMaterial();
                        break;
                    case "VO":
                        if (string.IsNullOrEmpty(SettingsManager.WoWFolder))
                            break;

                        try
                        {
                            var creatureXDIDB = dbcManager!.GetOrLoad("CreatureXDisplayInfo", CASC.BuildName).Result;
                            if (creatureXDIDB.AvailableColumns.Contains("CreatureDisplayInfoID") && creatureXDIDB.AvailableColumns.Contains("CreatureID"))
                            {
                                foreach (var creatureXDisplayInfo in creatureXDIDB.Values)
                                {
                                    SQLiteDB.InsertOrUpdateDisplayIDToCreatureID(int.Parse(creatureXDisplayInfo["CreatureDisplayInfoID"].ToString()!), int.Parse(creatureXDisplayInfo["CreatureID"].ToString()!));
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine("Error loading CreatureXDisplayInfo: " + e.Message);
                        }

                        var currentCreatureNames = SQLiteDB.GetCreatureNames();

                        if (!string.IsNullOrEmpty(SettingsManager.WoWFolder))
                        {
                            foreach (var creatureCacheFile in Directory.GetFiles(SettingsManager.WoWFolder, "creaturecache.wdb", SearchOption.AllDirectories))
                            {
                                var flavorDir = new DirectoryInfo(creatureCacheFile).Parent!.Parent!.Parent!.Parent!.Name;

                                // Don't bother with Classic or non-Flavor directories
                                if (flavorDir.Contains("classic") || !flavorDir.StartsWith('_'))
                                    continue;

                                // Skip if we don't have a build for this flavor
                                if (!CASC.AvailableBuilds.Where(x => x.Folder == flavorDir).Any())
                                    continue;

                                var productVersionByFlavor = CASC.AvailableBuilds.Where(x => x.Folder == flavorDir).First().Version;

                                if (productVersionByFlavor == null)
                                    continue;

                                Console.WriteLine("Loading " + creatureCacheFile + " for " + productVersionByFlavor);

                                var creatureCache = WDBReader.Read(creatureCacheFile, productVersionByFlavor);
                                foreach (var entry in creatureCache.entries)
                                {
                                    if (!currentCreatureNames.TryGetValue(entry.Key, out var currentCreatureName))
                                    {
                                        Console.WriteLine("Discovered new creature: " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                        SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                        currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                    }
                                    else if (currentCreatureName != entry.Value["Name[0]"] && creatureCache.clientBuild > SQLiteDB.creatureCache[(int)entry.Key])
                                    {
                                        Console.WriteLine("Updating creature name: " + currentCreatureName + " => " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                        SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                        currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                    }

                                    for (var i = 0; i < int.Parse(entry.Value["NumCreatureDisplays"]); i++)
                                    {
                                        SQLiteDB.InsertOrUpdateDisplayIDToCreatureID(int.Parse(entry.Value["CreatureDisplayInfoID[" + i + "]"]), (int)entry.Key);
                                    }
                                }
                            }
                        }

                        if (Directory.Exists("caches"))
                        {
                            foreach (var creatureCacheFile in Directory.GetFiles("caches", "creaturecache*", SearchOption.AllDirectories))
                            {
                                uint build = 0;

                                using (var ms = new ReadOnlyMemoryStream(System.IO.File.ReadAllBytes(creatureCacheFile)))
                                using (var bin = new BinaryReader(ms))
                                {
                                    bin.ReadUInt32();
                                    build = bin.ReadUInt32();
                                }

                                if (buildMap.TryGetValue(build, out var buildName))
                                {
                                    Console.WriteLine("Loading " + creatureCacheFile + " for " + buildName);
                                    var creatureCache = WDBReader.Read(creatureCacheFile, buildName);
                                    foreach (var entry in creatureCache.entries)
                                    {
                                        if (!currentCreatureNames.TryGetValue(entry.Key, out var currentCreatureName))
                                        {
                                            Console.WriteLine("Discovered new creature: " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                            SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                            currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                        }
                                        else if (currentCreatureName != entry.Value["Name[0]"] && creatureCache.clientBuild > SQLiteDB.creatureCache[(int)entry.Key])
                                        {
                                            Console.WriteLine("Updating creature name: " + currentCreatureName + " => " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                            SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                            currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                        }

                                        for (var i = 0; i < int.Parse(entry.Value["NumCreatureDisplays"]); i++)
                                        {
                                            SQLiteDB.InsertOrUpdateDisplayIDToCreatureID(int.Parse(entry.Value["CreatureDisplayInfoID[" + i + "]"]), (int)entry.Key);
                                        }
                                    }
                                }
                                else
                                {
                                    Console.WriteLine("No full build name found for build " + build);
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(form["creatureCacheWDBFilename"]) && System.IO.File.Exists(form["creatureCacheWDBFilename"]))
                        {
                            var creatureCache = WDBReader.Read(form["creatureCacheWDBFilename"], CASC.BuildName);
                            foreach (var entry in creatureCache.entries)
                            {
                                if (!currentCreatureNames.TryGetValue(entry.Key, out var currentCreatureName))
                                {
                                    Console.WriteLine("Discovered new creature: " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                    SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                    currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                }
                                else if (currentCreatureName != entry.Value["Name[0]"] && creatureCache.clientBuild > SQLiteDB.creatureCache[(int)entry.Key])
                                {
                                    Console.WriteLine("Updating creature name: " + currentCreatureName + " => " + entry.Value["Name[0]"] + " (" + entry.Key + ")");
                                    SQLiteDB.InsertOrUpdateCreature((int)entry.Key, entry.Value["Name[0]"], creatureCache.buildInfo.build);
                                    currentCreatureNames[entry.Key] = entry.Value["Name[0]"];
                                }

                                for (var i = 0; i < int.Parse(entry.Value["NumCreatureDisplays"]); i++)
                                {
                                    SQLiteDB.InsertOrUpdateDisplayIDToCreatureID(int.Parse(entry.Value["CreatureDisplayInfoID[" + i + "]"]), (int)entry.Key);
                                }
                            }
                        }

                        foreach (var buildDir in Directory.GetDirectories(SettingsManager.DBCFolder))
                        {
                            if (!System.IO.File.Exists(Path.Combine(buildDir, "dbfilesclient", "BroadcastText.db2")))
                                continue;

                            var buildName = Path.GetFileName(buildDir);

                            // Skip expansions lower than TWW
                            if (short.Parse(buildName.Split(".")[0]) < 11)
                                continue;

                            try
                            {
                                var broadcastTextDB = dbcManager!.GetOrLoad("BroadcastText", buildName, true).Result;

                                if (broadcastTextDB.AvailableColumns.Contains("Text_lang") && broadcastTextDB.AvailableColumns.Contains("Text1_lang") && broadcastTextDB.AvailableColumns.Contains("SoundKitID"))
                                {
                                    foreach (var broadcastText in broadcastTextDB.Values)
                                    {
                                        var soundKits = (uint[])broadcastText["SoundKitID"];
                                        if (soundKits.Length > 0)
                                        {
                                            SQLiteDB.InsertOrUpdateBroadcastText(int.Parse(broadcastText["ID"].ToString()!), broadcastText["Text_lang"].ToString()!, broadcastText["Text1_lang"].ToString()!, (int)soundKits[0], (int)soundKits[1], int.Parse(buildName.Split(".")[3]));
                                        }
                                    }
                                }
                            }
                            catch (Exception e)
                            {
                                Console.WriteLine("Error loading BroadcastText for build " + buildDir + ": " + e.Message);
                            }
                        }

                        Namer.NameVO(SQLiteDB.GetCreatureNames(), SQLiteDB.GetTextToSoundKitIDs(), SQLiteDB.GetCreatureToFDIDMap(), SQLiteDB.GetBroadcastTextIDToSoundKitIDs(), overrideVO);
                        break;
                    case "WMO":
                        Namer.NameWMO();
                        break;
                    case "WWF":
                        Namer.NameWWF();
                        break;
                    case "ContentHashes":
                        await Listfile.LoadContentHashes();
                        var knownHashes = WoWNamingLib.Namers.ContentHashNamer.knownHashes.Keys.ToHashSet();
                        var knownNames = WoWNamingLib.Namers.ContentHashNamer.knownHashes.Values.ToHashSet();

                        var search = "type:blp,!maptextures,available,!baked,multiuse,lookupmatch,!character,!interface,!minimaps,!maps,!_lod";
                        var listfileResults = Listfile.DoSearch(Listfile.NameMap, search);

                        var filesToCheck = new Dictionary<string, int>();
                        foreach (var result in listfileResults)
                        {
                            var basename = Path.GetFileNameWithoutExtension(result.Value);
                            if (!filesToCheck.ContainsKey(basename))
                                filesToCheck.Add(basename, result.Key);
                        }

                        var additionalHashes = new Dictionary<string, string>();

                        foreach (var fileToCheck in filesToCheck)
                        {
                            var basename = fileToCheck.Key;
                            var fdid = fileToCheck.Value;
                            var cKeys = CASC.GetCKeysAndFlagsByFDID(fdid);
                            if (cKeys.Count > 0)
                            {
                                var primaryCKey = Convert.ToHexStringLower(CASC.GetPreferredCKey(cKeys));
                                if (!knownHashes.Contains(primaryCKey) && !knownNames.Contains(basename, StringComparer.OrdinalIgnoreCase))
                                {
                                    knownHashes.Add(primaryCKey);
                                    knownNames.Add(basename);
                                    additionalHashes.Add(primaryCKey, basename);
                                }
                            }
                        }

                        Namer.NameByContentHashes(CASC.GetCKeyDict(), additionalHashes);
                        break;
                    case "Decals":
                        Namer.NameDecals();
                        break;
                    default:
                        throw new Exception("Got unknown namer: " + selectedNamer);
                }
                Console.WriteLine("Finished naming " + selectedNamer);
            }

            var newFiles = Namer.GetNewFiles();
            // Remove any new files that are already in the listfile with that exact name
            // TODO: This doesn't work, we're actually updating the current listfile with new names for certain things D:
            //foreach (var newFile in newFiles.ToList())
            //{
            //    if (Listfile.NameMap.TryGetValue(newFile.Key, out var currentName) && currentName.Equals(newFile.Value, StringComparison.Ordinal))
            //        newFiles.Remove(newFile.Key);
            //}

            return string.Join('\n', newFiles.OrderBy(x => x.Key).Select(x => x.Key + ";" + x.Value));
        }

        [HttpGet]
        [Route("diffNames")]
        public string DiffNames()
        {
            var FullListfile = new Dictionary<int, string>();
            foreach (var line in Listfile.GetLines())
            {
                if (string.IsNullOrEmpty(line))
                    continue;

                var splitLine = line.Split(";");
                var fdid = int.Parse(splitLine[0]);

                FullListfile.Add(fdid, splitLine[1]);
            }

            foreach (var entry in Listfile.Types)
            {
                if (FullListfile.ContainsKey(entry.Key))
                    continue;

                if (entry.Value == "m2" || entry.Value == "wmo")
                    FullListfile.Add(entry.Key, "models/" + entry.Key + "." + entry.Value);
            }

            var result = "";
            foreach(var entry in FullListfile)
            {
                if(Listfile.NameMap.TryGetValue(entry.Key, out var currentName) && currentName.Equals(entry.Value, StringComparison.Ordinal))
                    continue;

                result += entry.Key + ";" + entry.Value + "\n";
            }

            return result;
        }
         
        [HttpGet]
        [Route("suggestName")]
        public string SuggestName(int id)
        {
            var baseName = "";
            var folder = "";

            // Figure out likely folder based on any verified shared textures
            var childFiles = SQLiteDB.GetFilesByParent(id);
            foreach (var childFile in childFiles)
            {
                if (childFile.linkType != "m2 texture" || !Listfile.IsVerifiedFile((int)childFile.fileDataID))
                    continue;

                // this exists given above call succeeded, no need to trygetval
                var childFileName = Listfile.NameMap[(int)childFile.fileDataID];
                folder = Path.GetDirectoryName(childFileName)!.Replace("\\", "/");
            }

            if (string.IsNullOrEmpty(folder))
            {
                // No folder yet, use non-placeholder shared texture names instead
                foreach (var childFile in childFiles)
                {
                    if (childFile.linkType != "m2 texture" || Listfile.PlaceholderFiles.Contains((int)childFile.fileDataID) || !Listfile.NameMap.TryGetValue((int)childFile.fileDataID, out var childFileName))
                        continue;

                    folder = Path.GetDirectoryName(childFileName)!.Replace("\\", "/");
                }
            }

            // Spell names
            if (Model.spellNames.Count == 0)
                Model.LoadSpellMap();

            if (Model.spellNamesClean.TryGetValue((uint)id, out var spellNameClean))
            {
                baseName = Path.GetFileName(spellNameClean);

                if (string.IsNullOrEmpty(folder))
                    folder = "Spells/";
            }

            // If we have no better idea return current or generated name
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(baseName))
            {
                if (Listfile.NameMap.TryGetValue(id, out var currentFilename) && !string.IsNullOrEmpty(currentFilename))
                {
                    if (string.IsNullOrEmpty(folder))
                        folder = Path.GetDirectoryName(currentFilename)!.Replace("\\", "/");

                    if (string.IsNullOrEmpty(baseName))
                        baseName = Path.GetFileName(currentFilename);
                }
                else
                {
                    folder = "unknown/";

                    if (Listfile.Types.TryGetValue(id, out var type))
                        baseName = "unk_" + id + "." + type;
                    else
                        baseName = "unk_" + id + ".unk";
                }
            }

            if (!folder.EndsWith('/'))
                folder += '/';

            return folder + baseName;
        }
    }
}
