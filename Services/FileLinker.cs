using DBCD;
using DBCD.Providers;
using Microsoft.Data.Sqlite;
using wow.tools.local.Managers;
using wow.tools.local.Providers;
using WoWFormatLib.FileProviders;
using WoWFormatLib.FileReaders;

namespace wow.tools.local.Services
{
    public class Linker
    {
        private readonly DBCManager? dbcManager;
        private readonly DBDProvider? dbdProvider;

        public struct LinkedFile
        {
            public uint fileDataID;
            public string linkType;
        }

        private readonly SqliteCommand insertCmd;
        private readonly SqliteCommand clearCmd;
        public HashSet<int> existingParents = [];

        public Linker(IDBCManager dbcManager, IDBDProvider dbdProvider, IDBCProvider dbcProvider)
        {
            this.dbcManager = (DBCManager)dbcManager;
            this.dbdProvider = (DBDProvider)dbdProvider;

            insertCmd = new SqliteCommand("INSERT INTO wow_rootfiles_links VALUES (@parent, @child, @type)", SQLiteDB.dbConn);
            insertCmd.Parameters.AddWithValue("@parent", 0);
            insertCmd.Parameters.AddWithValue("@child", 0);
            insertCmd.Parameters.AddWithValue("@type", "");
            insertCmd.Prepare();

            clearCmd = new SqliteCommand("DELETE FROM wow_rootfiles_links WHERE parent = @parent", SQLiteDB.dbConn);
            clearCmd.Parameters.AddWithValue("@parent", 0);
            clearCmd.Prepare();

            using (var cmd = SQLiteDB.dbConn.CreateCommand())
            {
                cmd.CommandText = "SELECT parent FROM wow_rootfiles_links";

                var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    existingParents.Add(int.Parse(reader["parent"].ToString()!));
                }

                reader.Close();
            }

            if (!FileProvider.HasProvider(CASC.BuildName))
            {
                if (CASC.IsTACTSharpInit)
                {
                    var tact = new TACTSharpFileProvider();
                    tact.InitTACT(CASC.buildInstance);
                    FileProvider.SetProvider(tact, CASC.BuildName);
                }
            }
        }

        private static void InsertEntry(SqliteCommand cmd, uint fileDataID, string desc)
        {
            if (fileDataID == 0)
                return;

            try
            {
                cmd.Parameters[1].Value = fileDataID;
                cmd.Parameters[2].Value = desc;
                cmd.ExecuteNonQuery();
            }
            catch (Exception e)
            {
                if (!e.Message.Contains("UNIQUE constraint failed"))
                {
                    Console.WriteLine("Error inserting FDID (" + desc + "): " + e.Message);
                }
            }
        }

        public void LinkM2(uint fileDataID, bool forceRecheck = false, bool needTransaction = true)
        {
            if (!CASC.FileExists(fileDataID))
                return;

            SqliteTransaction? transaction = null;

            try
            {
                if (needTransaction)
                    transaction = SQLiteDB.dbConn.BeginTransaction();

                if (!forceRecheck)
                {
                    if (existingParents.Contains((int)fileDataID))
                    {
                        transaction?.Dispose();
                        return;
                    }
                }
                else
                {
                    if (needTransaction)
                        clearCmd.Transaction = transaction;

                    clearCmd.Parameters[0].Value = fileDataID;
                    clearCmd.ExecuteNonQuery();

                    if (needTransaction)
                    {
                        transaction?.Commit();
                        transaction?.Dispose();
                        transaction = SQLiteDB.dbConn.BeginTransaction();
                    }

                    existingParents.Remove((int)fileDataID);
                }

                if (needTransaction)
                    insertCmd.Transaction = transaction;

                try
                {
                    var reader = new M2Reader();
                    reader.LoadM2(fileDataID, false);

                    existingParents.Add((int)fileDataID);

                    insertCmd.Parameters[0].Value = fileDataID;

                    if (reader.model.textureFileDataIDs != null)
                    {
                        foreach (var textureID in reader.model.textureFileDataIDs)
                        {
                            InsertEntry(insertCmd, textureID, "m2 texture");
                        }
                    }

                    if (reader.model.animFileDataIDs != null)
                    {
                        foreach (var animFileID in reader.model.animFileDataIDs)
                        {
                            InsertEntry(insertCmd, animFileID.fileDataID, "m2 anim");
                        }
                    }

                    if (reader.model.skinFileDataIDs != null)
                    {
                        foreach (var skinFileID in reader.model.skinFileDataIDs)
                        {
                            InsertEntry(insertCmd, skinFileID, "m2 skin");
                        }
                    }

                    if (reader.model.boneFileDataIDs != null)
                    {
                        foreach (var boneFileID in reader.model.boneFileDataIDs)
                        {
                            InsertEntry(insertCmd, boneFileID, "m2 bone");
                        }
                    }

                    if (reader.model.recursiveParticleModelFileIDs != null)
                    {
                        foreach (var rpID in reader.model.recursiveParticleModelFileIDs)
                        {
                            InsertEntry(insertCmd, rpID, "m2 recursive particle");
                        }
                    }

                    if (reader.model.geometryParticleModelFileIDs != null)
                    {
                        foreach (var gpID in reader.model.geometryParticleModelFileIDs)
                        {
                            InsertEntry(insertCmd, gpID, "m2 geometry particle");
                        }
                    }

                    InsertEntry(insertCmd, reader.model.skelFileID, "m2 skel");
                    InsertEntry(insertCmd, reader.model.physFileID, "m2 phys");
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message);
                }

                if (needTransaction)
                {
                    transaction?.Commit();
                    transaction?.Dispose();
                }
            }
            catch (Exception e)
            {
                transaction?.Dispose();
                Console.WriteLine(e.Message + "\n" + e.StackTrace);
            }
        }

        public void LinkWMO(uint fileDataID, bool forceRecheck = false, bool needTransaction = true)
        {
            if (!CASC.FileExists(fileDataID))
                return;

            SqliteTransaction? transaction = null;

            try
            {
                if (!forceRecheck)
                {
                    if (existingParents.Contains((int)fileDataID))
                        return;
                }
                else
                {
                    clearCmd.Parameters[0].Value = fileDataID;
                    clearCmd.ExecuteNonQuery();
                    existingParents.Remove((int)fileDataID);
                }

                if (needTransaction)
                {
                    transaction = SQLiteDB.dbConn.BeginTransaction();
                    insertCmd.Transaction = transaction;
                }

                try
                {
                    var reader = new WMOReader();
                    var wmo = new WoWFormatLib.Structs.WMO.WMO();
                    try
                    {
                        wmo = reader.LoadWMO(fileDataID);
                    }
                    catch (NotSupportedException)
                    {
                        Console.WriteLine("[WMO] " + fileDataID + " is a group WMO, skipping..");
                        Listfile.SetFileType((int)fileDataID, "gwmo");
                        if (needTransaction)
                        {
                            transaction?.Dispose();
                        }
                        return;
                    }

                    existingParents.Add((int)fileDataID);

                    insertCmd.Parameters[0].Value = fileDataID;

                    var inserted = new List<uint>();

                    if (wmo.groupFileDataIDs != null)
                    {
                        foreach (var groupFileDataID in wmo.groupFileDataIDs)
                        {
                            InsertEntry(insertCmd, groupFileDataID, "wmo group");
                            Listfile.SetFileType((int)groupFileDataID, "gwmo");
                        }
                    }

                    if (wmo.doodadIds != null)
                    {
                        foreach (var doodadID in wmo.doodadIds)
                        {
                            if (inserted.Contains(doodadID))
                                continue;

                            inserted.Add(doodadID);

                            InsertEntry(insertCmd, doodadID, "wmo doodad");
                        }
                    }

                    if (wmo.textures == null && wmo.materials != null)
                    {
                        foreach (var material in wmo.materials)
                        {
                            if (material.texture1 != 0 && !inserted.Contains(material.texture1))
                            {
                                inserted.Add(material.texture1);
                                InsertEntry(insertCmd, material.texture1, "wmo texture");
                            }

                            if (material.texture2 != 0 && !inserted.Contains(material.texture2))
                            {
                                inserted.Add(material.texture2);
                                InsertEntry(insertCmd, material.texture2, "wmo texture");
                            }

                            if (material.texture3 != 0 && !inserted.Contains(material.texture3))
                            {
                                inserted.Add(material.texture3);
                                InsertEntry(insertCmd, material.texture3, "wmo texture");
                            }

                            if ((uint)material.shader == 23)
                            {
                                if (material.color3 != 0 && !inserted.Contains(material.color3))
                                {
                                    inserted.Add(material.color3);
                                    InsertEntry(insertCmd, material.color3, "wmo texture");
                                }

                                if (material.flags3 != 0 && !inserted.Contains(material.flags3))
                                {
                                    inserted.Add(material.flags3);
                                    InsertEntry(insertCmd, material.flags3, "wmo texture");
                                }

                                if (material.runtimeData0 != 0 && !inserted.Contains(material.runtimeData0))
                                {
                                    inserted.Add(material.runtimeData0);
                                    InsertEntry(insertCmd, material.runtimeData0, "wmo texture");
                                }

                                if (material.runtimeData1 != 0 && !inserted.Contains(material.runtimeData1))
                                {
                                    inserted.Add(material.runtimeData1);
                                    InsertEntry(insertCmd, material.runtimeData1, "wmo texture");
                                }

                                if (material.runtimeData2 != 0 && !inserted.Contains(material.runtimeData2))
                                {
                                    inserted.Add(material.runtimeData2);
                                    InsertEntry(insertCmd, material.runtimeData2, "wmo texture");
                                }

                                if (material.runtimeData3 != 0 && !inserted.Contains(material.runtimeData3))
                                {
                                    inserted.Add(material.runtimeData3);
                                    InsertEntry(insertCmd, material.runtimeData3, "wmo texture");
                                }
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message + "\n" + e.StackTrace);
                }

                if (needTransaction)
                {
                    transaction?.Commit();
                    transaction?.Dispose();
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message + "\n" + e.StackTrace);
                transaction?.Dispose();
            }
        }

        public void LinkWDT(int wdtid, bool forceRecheck = false)
        {
            SqliteTransaction? transaction = null;

            try
            {
                if (!forceRecheck)
                {
                    if (existingParents.Contains(wdtid))
                        return;
                }
                else
                {
                    clearCmd.Parameters[0].Value = wdtid;
                    clearCmd.ExecuteNonQuery();

                    existingParents.Remove(wdtid);
                }

                if (!Listfile.NameMap.TryGetValue(wdtid, out var wdtFilename))
                {
                    Console.WriteLine("Unable to find filename for WDT " + wdtid + ", skipping linking!");
                    return;
                }

                if (wdtFilename.Contains("_mpv") || wdtFilename.Contains("_lgt") || wdtFilename.Contains("_occ") || wdtFilename.Contains("_fogs") || wdtFilename.Contains("_preload"))
                    return;

                Console.WriteLine("[WDT] Loading " + wdtid + " (" + wdtFilename + ")");

                var alreadyInsertedQuery = new SqliteCommand("SELECT child FROM wow_rootfiles_links WHERE parent = @parent", SQLiteDB.dbConn);
                alreadyInsertedQuery.Parameters.AddWithValue("@parent", 0);
                insertCmd.Parameters[0].Value = wdtid;

                try
                {
                    var wdtreader = new WDTReader();
                    wdtreader.LoadWDT((uint)wdtid);

                    transaction = SQLiteDB.dbConn.BeginTransaction();
                    insertCmd.Transaction = transaction;

                    if (wdtreader.wdtfile.modf.entries != null && wdtreader.wdtfile.modf.entries.Length > 0 && wdtreader.wdtfile.modf.entries[0].mwidEntry != 0 && !existingParents.Contains(wdtid))
                    {
                        InsertEntry(insertCmd, wdtreader.wdtfile.modf.entries[0].mwidEntry, "wdt wmo");
                    }

                    foreach (var records in wdtreader.wdtfile.tileFiles)
                    {
                        // Switch to WDT fdid (previous could be ADT fdid)
                        insertCmd.Parameters[0].Value = wdtid;

                        if (!existingParents.Contains(wdtid))
                        {
                            InsertEntry(insertCmd, records.Value.rootADT, "root adt");
                            InsertEntry(insertCmd, records.Value.tex0ADT, "tex0 adt");
                            InsertEntry(insertCmd, records.Value.lodADT, "lod adt");
                            InsertEntry(insertCmd, records.Value.obj0ADT, "obj0 adt");
                            InsertEntry(insertCmd, records.Value.obj1ADT, "obj1 adt");
                            InsertEntry(insertCmd, records.Value.mapTexture, "map texture");
                            InsertEntry(insertCmd, records.Value.mapTextureN, "mapn texture");
                            InsertEntry(insertCmd, records.Value.minimapTexture, "minimap texture");
                        }

                        if (records.Value.rootADT == 0)
                            continue;

                        //if (existingParents.Contains((int)records.Value.rootADT))
                        //    continue;

                        // Switch to ADT FDID                            
                        insertCmd.Parameters[0].Value = records.Value.rootADT;

                        var inserted = new HashSet<uint>();

                        insertCmd.Transaction.Commit();

                        alreadyInsertedQuery.Parameters[0].Value = records.Value.rootADT;
                        using (var reader = alreadyInsertedQuery.ExecuteReader())
                        {
                            while (reader.Read())
                                inserted.Add((uint)reader.GetInt32(0));
                        }

                        transaction = SQLiteDB.dbConn.BeginTransaction();
                        insertCmd.Transaction = transaction;

                        var adtreader = new ADTReader();
                        adtreader.readMCNKs = false;

                        try
                        {
                            adtreader.LoadADT(wdtreader.wdtfile, records.Key.Item1, records.Key.Item2);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine(e.Message);
                            continue;
                        }

                        if (adtreader.adtfile.objects.m2Names.filenames != null)
                        {
                            Console.WriteLine(records.Value.rootADT + " is still using old filenames, skipping!");
                        }
                        else
                        {
                            foreach (var worldmodel in adtreader.adtfile.objects.worldModels.entries)
                            {
                                if (inserted.Contains(worldmodel.mwidEntry))
                                    continue;

                                inserted.Add(worldmodel.mwidEntry);
                                InsertEntry(insertCmd, worldmodel.mwidEntry, "adt worldmodel");
                            }

                            foreach (var doodad in adtreader.adtfile.objects.models.entries)
                            {
                                if (inserted.Contains(doodad.mmidEntry))
                                    continue;

                                InsertEntry(insertCmd, doodad.mmidEntry, "adt doodad");
                                inserted.Add(doodad.mmidEntry);
                            }
                        }

                        foreach (var texture in adtreader.adtfile.diffuseTextureFileDataIDs)
                        {
                            if (texture == 0 || inserted.Contains(texture))
                                continue;

                            InsertEntry(insertCmd, texture, "adt diffuse texture");
                        }

                        foreach (var texture in adtreader.adtfile.heightTextureFileDataIDs)
                        {
                            if (texture == 0 || inserted.Contains(texture))
                                continue;

                            InsertEntry(insertCmd, texture, "adt height texture");
                        }
                    }

                    transaction?.Commit();
                    transaction?.Dispose();
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message + "\n" + e.StackTrace);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message + "\n" + e.StackTrace);
                transaction?.Dispose();
            }
        }
        public void LinkDB2()
        {
            if (dbdProvider == null || dbcManager == null)
                throw new Exception("dbdProvider or dbcManager is null, cannot link DB2 files");

            // bootleg fk search
            var relationsToCol = dbdProvider.GetRelationsToColumn("FileData::ID", true);

            Console.WriteLine("Got " + relationsToCol.Count + " relations to FileData::ID");

            var existingDB2Refs = new Dictionary<int, HashSet<int>>();
            var existingDB2Query = new SqliteCommand("SELECT parent, child FROM wow_rootfiles_links WHERE type = 'db2 ref'", SQLiteDB.dbConn);
            using (var reader = existingDB2Query.ExecuteReader())
            {
                while (reader.Read())
                {
                    var parent = reader.GetInt32(0);
                    var child = reader.GetInt32(1);

                    if (!existingDB2Refs.ContainsKey(parent))
                        existingDB2Refs[parent] = new HashSet<int>();

                    existingDB2Refs[parent].Add(child);
                }
            }

            var db2transaction = SQLiteDB.dbConn.BeginTransaction();
            insertCmd.Transaction = db2transaction;

            foreach (var target in relationsToCol)
            {
                var split = target.Split("::");
                if (split.Length != 2)
                    continue;

                var name = split[0];
                var col = split[1];
                var build = CASC.BuildName;
                var useHotfixes = false;

                IDBCDStorage storage;

                var results = new List<int>();

                try
                {
                    storage = dbcManager.GetOrLoad(name, build, useHotfixes).Result;
                }
                catch (Exception e)
                {
                    Console.WriteLine("Error loading DBC: " + e.Message);
                    continue;
                }

                if (storage.Values.Count == 0)
                    continue;

                if (!storage.AvailableColumns.Contains(col))
                {
                    Console.WriteLine("Column " + col + " not found in DBC " + name);
                    continue;
                }

                foreach (var row in storage.Values)
                {
                    var value = row[col];

                    if (value is Array array)
                    {
                        foreach (var item in array)
                        {
                            try
                            {
                                var intVal = Convert.ToInt32(item);
                                if (intVal > 0 && intVal != int.MaxValue)
                                    results.Add(intVal);
                            }
                            catch (Exception e)
                            {
                                Console.WriteLine("Error converting value " + item.ToString() + " to int: " + e.Message);
                                continue;
                            }
                        }
                    }
                    else
                    {
                        try
                        {
                            var intVal = Convert.ToInt32(value);

                            if (intVal > 0 && intVal != int.MaxValue)
                                results.Add(intVal);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine("Error converting value " + value.ToString() + " to int: " + e.Message);
                            continue;
                        }
                    }
                }

                if (!DBDManifest.DB2Map.TryGetValue(name, out var db2Manifest))
                {
                    Console.WriteLine("No DB2 mapping found for " + name);
                    continue;
                }

                insertCmd.Parameters[0].Value = db2Manifest.db2FileDataID;

                if (results.Count == 0)
                    continue;

                results = results.Distinct().ToList();
                var existingChildren = existingDB2Refs.TryGetValue(db2Manifest.db2FileDataID, out HashSet<int>? existing) ? existing : new HashSet<int>();
                results = results.Except(existingChildren).ToList();

                if (results.Count == 0)
                    continue;

                Console.WriteLine("Inserting " + results.Count + " new DB2 references from " + name + "::" + col);

                foreach (var result in results)
                {
                    InsertEntry(insertCmd, (uint)result, "db2 ref");
                }
            }

            db2transaction.Commit();
        }

        public void Link(bool fullrun = false)
        {
            #region M2
            if (!Listfile.TypeMap.TryGetValue("m2", out var m2ids))
            {
                Console.WriteLine("Unable to get M2 files, make sure types have been detected at least once.");
                return;
            }

            var processedM2s = 0;

            var transaction = SQLiteDB.dbConn.BeginTransaction();
            insertCmd.Transaction = transaction;

            foreach (var m2 in m2ids)
            {
                LinkM2((uint)m2, fullrun, false);

                processedM2s++;

                if (processedM2s % 1000 == 0)
                {
                    transaction.Commit();
                    transaction = SQLiteDB.dbConn.BeginTransaction();
                    insertCmd.Transaction = transaction;
                }

                Console.Write("\rM2s processed: " + processedM2s + "/" + m2ids.Count);
            }

            transaction.Commit();

            Console.WriteLine();
            #endregion

            #region WMO
            if (!Listfile.TypeMap.TryGetValue("wmo", out var wmoids))
            {
                Console.WriteLine("Unable to get WMO files, make sure types have been detected at least once.");
                return;
            }

            var processedWMOs = 0;
            transaction = SQLiteDB.dbConn.BeginTransaction();
            insertCmd.Transaction = transaction;
            foreach (var wmo in wmoids)
            {
                LinkWMO((uint)wmo, fullrun, false);

                processedWMOs++;

                if (processedM2s % 1000 == 0)
                {
                    transaction.Commit();
                    transaction = SQLiteDB.dbConn.BeginTransaction();
                    insertCmd.Transaction = transaction;
                }

                Console.Write("\rWMOs processed: " + processedWMOs + "/" + wmoids.Count);
            }

            transaction.Commit();

            Console.WriteLine();
            #endregion

            #region Maps
            if (!Listfile.TypeMap.TryGetValue("wdt", out var wdtids))
            {
                Console.WriteLine("Unable to get WDT files, make sure types have been detected at least once.");
                return;
            }

            foreach (var wdtid in wdtids)
            {
                LinkWDT(wdtid, fullrun);
            }
            #endregion

            #region DB2

            try
            {
                LinkDB2();
            }
            catch (Exception e)
            {
                Console.WriteLine("Error linking DB2: " + e.Message + "\n" + e.StackTrace);
            }

            Console.WriteLine();
            #endregion
        }
    }
}
