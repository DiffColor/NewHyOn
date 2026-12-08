using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TurtleTools;


namespace AndoW_Manager
{
    public class PlayerInfoManager : RethinkDbManagerBase<PlayerInfoClass>
    {
        public List<PlayerInfoClass> g_PlayerInfoClassList = new List<PlayerInfoClass>();
        public event EventHandler AuthValidationChanged;

        public PlayerInfoManager()
            : base(RethinkDbConfigurator.GetDataDatabaseName(), nameof(PlayerInfoManager), "id")
        {
            EnsureWeeklyScheduleTable();
            ReloadFromDatabase();

            SetDefaultEditorStyle();
        }

        private void SetDefaultEditorStyle()
        {
            int countLand = 0;
            foreach (PlayerInfoClass pic in g_PlayerInfoClassList)
            {
                if(pic.PIF_IsLandScape)
                    countLand++;
            }

            if (countLand >= (float)g_PlayerInfoClassList.Count / 2)
            {
                MainWindow.Instance.isPortraitEditor = false;
            }
        }


        public void ReloadFromDatabase()
        {
            g_PlayerInfoClassList = SortPlayers(LoadAllDocuments());
        }

        public async Task ReloadFromDatabaseAsync()
        {
            List<PlayerInfoClass> loadedPlayers = await Task.Run(() => SortPlayers(LoadAllDocuments()));
            g_PlayerInfoClassList = loadedPlayers;
        }

        public DataTable GetPlayerTempTableForAndroid(string playername)
        {
            DataTable tempTable = new DataTable("TB_PlayerInfo");
            tempTable.Columns.Add("PIF_PlayerName", typeof(string));
            tempTable.Columns.Add("PIF_CurrentPlayList", typeof(string));
            tempTable.Columns.Add("PIF_IsLandScape", typeof(bool));

            string normalizedPlayerName = NormalizePlayerName(playername);
            foreach (PlayerInfoClass tempClass in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(tempClass.PIF_PlayerName, normalizedPlayerName))
                {
                    DataRow dr = tempTable.NewRow();

                    dr["PIF_PlayerName"] = tempClass.PIF_PlayerName;
                    dr["PIF_CurrentPlayList"] = tempClass.PIF_CurrentPlayList;
                    dr["PIF_IsLandScape"] = tempClass.PIF_IsLandScape;

                    tempTable.Rows.Add(dr);

                    break;
                }
            }

            return tempTable;
        }

        public bool CheckExistSamename(string paramPlayerName)
        {
            string normalizedPlayerName = NormalizePlayerName(paramPlayerName);
            bool IsSameExist = false;
            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, normalizedPlayerName))
                {
                    IsSameExist = true;
                    break;
                }

            }

            return IsSameExist;
        }

        public List<string> GetDisplayTypeDeviceNameList()
        {
            List<string> resultStrList = new List<string>();
            //resultStrList.Clear();

            //foreach (PageInfoClass item in g_PageInfoClassList)
            //{
            //    if (item.DIC_DeviceType == "LCD")
            //    {
            //        resultStrList.Add(item.DIC_DeviceName);
            //        break;
            //    }
            //}
            return resultStrList;
        }

        public PlayerInfoClass GetPlayerInfoByName(string paramPlayerName)
        {
            PlayerInfoClass resultCls = new PlayerInfoClass();
            resultCls.CleanDataField();
            string normalizedPlayerName = NormalizePlayerName(paramPlayerName);

            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, normalizedPlayerName))
                {
                    resultCls.CopyData(item);
                    break;
                }
            }

            return resultCls;
        }

        public void AddPlayerInfoClass(PlayerInfoClass paramCls)
        {
           // ReloadFromDatabase();

            PlayerInfoClass tmpCls = new PlayerInfoClass();
            tmpCls.CopyData(paramCls);
            tmpCls.PIF_PlayerName = NormalizePlayerName(tmpCls.PIF_PlayerName);
            if (string.IsNullOrWhiteSpace(tmpCls.PIF_PlayerName))
            {
                return;
            }

            if (tmpCls.PIF_Order <= 0)
            {
                tmpCls.PIF_Order = g_PlayerInfoClassList.Count + 1;
            }

            PlayerInfoClass existing = g_PlayerInfoClassList
                .FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, tmpCls.PIF_PlayerName));
            if (existing != null)
            {
                tmpCls.PIF_GUID = existing.PIF_GUID;
                tmpCls.PIF_Order = existing.PIF_Order <= 0 ? tmpCls.PIF_Order : existing.PIF_Order;
                existing.CopyData(tmpCls);
                SavePlayer(existing);
                g_PlayerInfoClassList = SortPlayers(g_PlayerInfoClassList);
                return;
            }

            g_PlayerInfoClassList.Add(tmpCls);
            g_PlayerInfoClassList = SortPlayers(g_PlayerInfoClassList);
            SavePlayer(tmpCls);
        }

        public void UpdatePlayerInfoListAtBatchWindow(List<PlayerInfoClass> paramList, string paramGroupName)
        {
            foreach (PlayerInfoClass item in paramList)
            {
                foreach (PlayerInfoClass originitem in g_PlayerInfoClassList)
                {
                    if (item.PIF_GUID == originitem.PIF_GUID)
                    {
                        originitem.CopyData(item);
                        SavePlayer(originitem);
                    }
                    //PlayerInfoClass tmpCls = new PlayerInfoClass();
                    //tmpCls.CopyData(item);
                    //g_PlayerInfoClassList.Add(tmpCls);
                }
            }

            g_PlayerInfoClassList = SortPlayers(g_PlayerInfoClassList);
        }

        // baseline: 편집 창을 열 때의 스냅샷. 이 값과 달라진 필드만 DB에 기록한다.
        public void UpdatePlayerInfoList(List<PlayerInfoClass> paramList, IEnumerable<PlayerInfoClass> baseline = null)
        {
            if (paramList == null)
            {
                return;
            }

            var baselineById = new Dictionary<string, PlayerInfoClass>(StringComparer.CurrentCultureIgnoreCase);
            foreach (PlayerInfoClass item in (baseline ?? Enumerable.Empty<PlayerInfoClass>())
                .Where(x => x != null && string.IsNullOrWhiteSpace(x.PIF_GUID) == false))
            {
                baselineById[item.PIF_GUID] = item;
            }

            int order = 1;
            foreach (PlayerInfoClass item in paramList.Where(x => x != null))
            {
                item.PIF_PlayerName = NormalizePlayerName(item.PIF_PlayerName);
                if (item.PIF_Order <= 0)
                {
                    item.PIF_Order = order;
                }
                order++;
            }

            bool hasDuplicateName = paramList
                .Where(x => x != null && string.IsNullOrWhiteSpace(x.PIF_PlayerName) == false)
                .GroupBy(x => NormalizePlayerName(x.PIF_PlayerName), StringComparer.CurrentCultureIgnoreCase)
                .Any(group => group.Count() > 1);
            if (hasDuplicateName)
            {
                throw new InvalidOperationException("동일한 플레이어 이름이 존재합니다.");
            }

            var incomingIds = new HashSet<string>(paramList
                .Where(x => x != null && string.IsNullOrWhiteSpace(x.PIF_GUID) == false)
                .Select(x => x.PIF_GUID), StringComparer.CurrentCultureIgnoreCase);

            foreach (PlayerInfoClass existing in g_PlayerInfoClassList.ToList())
            {
                if (string.IsNullOrWhiteSpace(existing.PIF_GUID))
                {
                    continue;
                }

                if (incomingIds.Contains(existing.PIF_GUID))
                {
                    continue;
                }

                g_PlayerInfoClassList.Remove(existing);
                RemovePlayerFromDatabase(existing);
            }

            foreach (PlayerInfoClass item in paramList.Where(x => x != null))
            {
                PlayerInfoClass tmpCls = new PlayerInfoClass();
                tmpCls.CopyData(item);
                if (string.IsNullOrWhiteSpace(tmpCls.PIF_GUID))
                {
                    tmpCls.PIF_GUID = Guid.NewGuid().ToString();
                }

                int index = g_PlayerInfoClassList.FindIndex(x => x.PIF_GUID == tmpCls.PIF_GUID);
                if (index >= 0)
                {
                    PlayerInfoClass original = baselineById.TryGetValue(tmpCls.PIF_GUID, out PlayerInfoClass snapshot)
                        ? snapshot
                        : g_PlayerInfoClassList[index];
                    g_PlayerInfoClassList[index] = tmpCls;
                    SavePlayerChanges(original, tmpCls);
                }
                else
                {
                    g_PlayerInfoClassList.Add(tmpCls);
                    SavePlayer(tmpCls);
                }
            }

            g_PlayerInfoClassList = SortPlayers(g_PlayerInfoClassList);
        }

        public void UpdatePlayerOrderOnly(IEnumerable<PlayerInfoClass> orderedPlayers)
        {
            if (orderedPlayers == null)
            {
                return;
            }

            int order = 1;
            HashSet<string> updatedKeys = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (PlayerInfoClass item in orderedPlayers.Where(x => x != null))
            {
                PlayerInfoClass target = null;
                string targetKey = string.Empty;
                if (string.IsNullOrWhiteSpace(item.PIF_GUID) == false)
                {
                    target = g_PlayerInfoClassList.FirstOrDefault(x => x.PIF_GUID == item.PIF_GUID);
                    targetKey = "id:" + item.PIF_GUID.Trim();
                }

                if (target == null && string.IsNullOrWhiteSpace(item.PIF_PlayerName) == false)
                {
                    target = g_PlayerInfoClassList.FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, item.PIF_PlayerName));
                    targetKey = "name:" + item.PIF_PlayerName.Trim();
                }

                if (target == null || string.IsNullOrWhiteSpace(targetKey) || updatedKeys.Contains(targetKey))
                {
                    continue;
                }

                if (target.PIF_Order != order)
                {
                    target.PIF_Order = order;
                    Upsert(target);
                }

                item.PIF_Order = order;
                updatedKeys.Add(targetKey);
                order++;
            }

            g_PlayerInfoClassList = SortPlayers(g_PlayerInfoClassList);
        }


        public void EditPlayerDefaultPlayList(PlayerInfoClass paramCls)
        {
            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, paramCls.PIF_PlayerName))
                {
                    item.PIF_DefaultPlayList = paramCls.PIF_DefaultPlayList;
                    SavePlayer(item);
                    break;
                }
            }
        }

        public void EditPlayerDefaultPlayList(string pname, string listname)
        {
            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, pname))
                {
                    item.PIF_DefaultPlayList = listname;
                    SavePlayer(item);
                    break;
                }
            }
        }

        public void ClearPlaylistReferences(string playlistName)
        {
            if (string.IsNullOrWhiteSpace(playlistName))
            {
                return;
            }

            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (item == null)
                {
                    continue;
                }

                bool changed = false;

                if (!string.IsNullOrWhiteSpace(item.PIF_DefaultPlayList)
                    && item.PIF_DefaultPlayList.Equals(playlistName, StringComparison.CurrentCultureIgnoreCase))
                {
                    item.PIF_DefaultPlayList = string.Empty;
                    changed = true;
                }

                if (changed)
                {
                    SavePlayer(item);
                }
            }
        }

        public void DeleteDataClassInfo(PlayerInfoClass oldCls)
        {
            if (oldCls == null)
            {
                return;
            }

            PlayerInfoClass target = g_PlayerInfoClassList.FirstOrDefault(item =>
                string.IsNullOrWhiteSpace(oldCls.PIF_GUID) == false &&
                item.PIF_GUID == oldCls.PIF_GUID);
            if (target == null)
            {
                target = g_PlayerInfoClassList.FirstOrDefault(item => IsSamePlayerName(item.PIF_PlayerName, oldCls.PIF_PlayerName));
            }
            if (target == null)
            {
                return;
            }

            g_PlayerInfoClassList.Remove(target);

            if (!string.IsNullOrWhiteSpace(target.PIF_GUID))
            {
                var weeklyManager = new WeeklyInfoManagerClass();
                weeklyManager.DeleteWeeklySchedule(target.PIF_GUID);
            }

            RemovePlayerFromDatabase(target);
        }


        public void EditDeviceInfoClass(PlayerInfoClass oldCls, PlayerInfoClass newCls)
        {
            try
            {
                if (oldCls == null || newCls == null)
                {
                    return;
                }

                PlayerInfoClass tmpCls = new PlayerInfoClass();
                tmpCls.CopyData(newCls);
                tmpCls.PIF_PlayerName = NormalizePlayerName(tmpCls.PIF_PlayerName);
                if (string.IsNullOrWhiteSpace(tmpCls.PIF_PlayerName))
                {
                    return;
                }

                int idx = g_PlayerInfoClassList.FindIndex(item =>
                    string.IsNullOrWhiteSpace(oldCls.PIF_GUID) == false &&
                    item.PIF_GUID == oldCls.PIF_GUID);
                if (idx < 0)
                {
                    idx = g_PlayerInfoClassList.FindIndex(item => IsSamePlayerName(item.PIF_PlayerName, oldCls.PIF_PlayerName));
                }
                if (idx < 0)
                {
                    return;
                }

                bool duplicatedName = g_PlayerInfoClassList.Any(item =>
                    item != null &&
                    item.PIF_GUID != g_PlayerInfoClassList[idx].PIF_GUID &&
                    IsSamePlayerName(item.PIF_PlayerName, tmpCls.PIF_PlayerName));
                if (duplicatedName)
                {
                    return;
                }

                //g_DeviceInfoClassList.Add(tmpCls);
                g_PlayerInfoClassList[idx] = tmpCls;
                SavePlayer(tmpCls);
            }
            catch { }
        }

        public void SetMacAddressForPlayer(string playerName, string macAddr)
        {
            string normalizedMac = AuthTools.NormalizeMacAddress(macAddr);
            if (string.IsNullOrWhiteSpace(normalizedMac))
            {
                normalizedMac = string.Empty;
            }

            List<PlayerInfoClass> changedPlayers = new List<PlayerInfoClass>();
            string normalizedPlayerName = NormalizePlayerName(playerName);
            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, normalizedPlayerName))
                {
                    item.PIF_MacAddress = normalizedMac;
                    changedPlayers.Add(item);
                } else if(string.IsNullOrWhiteSpace(normalizedMac) == false && item.PIF_MacAddress == normalizedMac)
                {
                    item.PIF_MacAddress = string.Empty;
                    changedPlayers.Add(item);
                }
            }

            foreach (PlayerInfoClass player in changedPlayers.Distinct())
            {
                SavePlayer(player);
            }
        }

        public void SetIPForPlayer(string playerName, string ip)
        {
            List<PlayerInfoClass> changedPlayers = new List<PlayerInfoClass>();
            string normalizedPlayerName = NormalizePlayerName(playerName);
            foreach (PlayerInfoClass item in g_PlayerInfoClassList)
            {
                if (IsSamePlayerName(item.PIF_PlayerName, normalizedPlayerName))
                {
                    item.PIF_IPAddress = ip;
                    changedPlayers.Add(item);
                } else if(string.IsNullOrWhiteSpace(ip) == false && item.PIF_IPAddress == ip)
                {
                    item.PIF_IPAddress = string.Empty;
                    changedPlayers.Add(item);
                }
            }

            foreach (PlayerInfoClass player in changedPlayers.Distinct())
            {
                SavePlayer(player);
            }
        }
        public string GetPlayerIP(string pname)
        {
            try
            {
                object _obj = g_PlayerInfoClassList.FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, pname));

                if (_obj == null)
                    return string.Empty;

                PlayerInfoClass _pic = _obj as PlayerInfoClass;

                return _pic.PIF_IPAddress;
            }
            catch (Exception e) { }

            return string.Empty;
        }

        public string GetPlayerMAC(string pname)
        {
            try
            {
                object _obj = g_PlayerInfoClassList.FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, pname));

                if (_obj == null)
                    return string.Empty;

                PlayerInfoClass _pic = _obj as PlayerInfoClass;

                return _pic.PIF_MacAddress;
            }
            catch (Exception e) { }

            return string.Empty;
        }

        private PlayerInfoClass GetTrackedPlayer(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName))
            {
                return null;
            }

            PlayerInfoClass player = g_PlayerInfoClassList
                .FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, playerName));
            if (player != null)
            {
                return player;
            }

            player = Find(x => IsSamePlayerName(x.PIF_PlayerName, playerName))
                .FirstOrDefault();
            if (player != null)
            {
                g_PlayerInfoClassList.Add(player);
            }
            return player;
        }

        private void SavePlayer(PlayerInfoClass player)
        {
            if (player == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(player.PIF_GUID))
            {
                player.PIF_GUID = Guid.NewGuid().ToString();
            }

            Upsert(player);
            EnsureWeeklyScheduleForPlayer(player);
        }

        // 편집에서 바뀐 필드만 부분 갱신한다.
        // 플레이어가 그 사이 기록한 값(IP, MAC, 현재 재생목록 등)을 옛 값으로 덮어쓰지 않기 위함.
        private void SavePlayerChanges(PlayerInfoClass original, PlayerInfoClass updated)
        {
            if (original == null)
            {
                SavePlayer(updated);
                return;
            }

            JObject before = JObject.FromObject(original);
            JObject after = JObject.FromObject(updated);
            JObject changed = new JObject();
            foreach (JProperty prop in after.Properties())
            {
                if (prop.Name == "id")
                {
                    continue;
                }

                if (JToken.DeepEquals(before[prop.Name], prop.Value) == false)
                {
                    changed[prop.Name] = prop.Value;
                }
            }

            UpdateFields(updated.PIF_GUID, changed);
            EnsureWeeklyScheduleForPlayer(updated);
        }

        private static void EnsureWeeklyScheduleTable()
        {
            new WeeklyInfoManagerClass();
        }

        private static void EnsureWeeklyScheduleForPlayer(PlayerInfoClass player)
        {
            if (player == null || string.IsNullOrWhiteSpace(player.PIF_GUID))
            {
                return;
            }

            var weeklyManager = new WeeklyInfoManagerClass();
            weeklyManager.EnsureWeeklySchedule(player.PIF_GUID, player.PIF_PlayerName);
        }

        private void RemovePlayerFromDatabase(PlayerInfoClass player)
        {
            if (player == null || string.IsNullOrWhiteSpace(player.PIF_GUID))
            {
                return;
            }

            DeleteMany(x => x.PIF_GUID == player.PIF_GUID);
        }

        public void SetPendingCommand(string playerName, string command)
        {
            if (string.IsNullOrWhiteSpace(playerName))
            {
                return;
            }

            var player = g_PlayerInfoClassList
                .FirstOrDefault(x => IsSamePlayerName(x.PIF_PlayerName, playerName));

            if (player == null)
            {
                var dbPlayer = Find(x => IsSamePlayerName(x.PIF_PlayerName, playerName))
                    .FirstOrDefault();
                if (dbPlayer == null)
                {
                    return;
                }

                player = dbPlayer;
                g_PlayerInfoClassList.Add(player);
            }

            player.PendingCommand = command ?? string.Empty;
            Upsert(player);
        }

        public void SetAuthKeyForPlayer(string playerName, string authKey)
        {
            if (TryParseAuthPayload(authKey) != null)
            {
                return;
            }

            PlayerInfoClass player = GetTrackedPlayer(playerName);
            if (player == null)
            {
                return;
            }

            player.PIF_AuthKey = authKey ?? string.Empty;
            SavePlayer(player);
            RequestAuthValidation(player, forceRefresh: true);
        }

        public void SetLegacyAuthKeyForPlayer(string playerName, string deviceFingerprint, string authKey)
        {
            if (TryParseAuthPayload(authKey) != null)
            {
                return;
            }

            PlayerInfoClass player = GetTrackedPlayer(playerName);
            if (player == null)
            {
                return;
            }

            string normalizedFingerprint = AuthTools.NormalizeMacAddress(deviceFingerprint);
            if (!string.IsNullOrWhiteSpace(normalizedFingerprint))
            {
                player.PIF_MacAddress = normalizedFingerprint;
            }

            player.PIF_AuthKey = authKey ?? string.Empty;
            SavePlayer(player);
            RequestAuthValidation(player, forceRefresh: true);
        }

        public bool IsLegacyDeviceAuthenticationCandidate(PlayerInfoClass player)
        {
            if (player == null)
            {
                return false;
            }

            string deviceFingerprint = AuthTools.NormalizeMacAddress(player.PIF_MacAddress);
            if (string.IsNullOrWhiteSpace(deviceFingerprint))
            {
                return false;
            }

            string authKey = player.PIF_AuthKey?.Trim() ?? string.Empty;
            if (TryParseAuthPayload(authKey) != null)
            {
                return false;
            }

            return HasValidLegacyAuthKey(player, authKey) == false;
        }

        public bool HasValidAuthKey(string playerName)
        {
            PlayerInfoClass player = GetTrackedPlayer(playerName);
            return HasValidAuthKey(player);
        }

        public bool HasValidAuthKey(PlayerInfoClass player)
        {
            if (player == null)
            {
                return false;
            }

            string authKey = player.PIF_AuthKey?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(authKey))
            {
                return false;
            }

            JObject payload = TryParseAuthPayload(authKey);
            if (payload != null)
            {
                return IsLicenseHubAuthPayload(payload);
            }

            return HasValidLegacyAuthKey(player, authKey);
        }

        public async Task<bool> RefreshAuthenticationStateAsync(
            PlayerInfoClass player,
            CancellationToken cancellationToken)
        {
            if (player == null)
            {
                return false;
            }

            string playerId = player.PIF_GUID?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            PlayerInfoClass refreshedPlayer = await FindByIdAsync(playerId, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (refreshedPlayer == null)
            {
                return false;
            }

            PlayerInfoClass trackedPlayer = g_PlayerInfoClassList.FirstOrDefault(x =>
                x != null &&
                x.PIF_GUID == playerId);

            cancellationToken.ThrowIfCancellationRequested();
            if (trackedPlayer != null)
            {
                trackedPlayer.PIF_AuthKey = refreshedPlayer.PIF_AuthKey ?? string.Empty;
                trackedPlayer.PIF_MacAddress = refreshedPlayer.PIF_MacAddress ?? string.Empty;
            }

            if (!ReferenceEquals(player, trackedPlayer))
            {
                player.PIF_AuthKey = refreshedPlayer.PIF_AuthKey ?? string.Empty;
                player.PIF_MacAddress = refreshedPlayer.PIF_MacAddress ?? string.Empty;
            }

            return true;
        }

        public void RequestAuthValidation(PlayerInfoClass player, bool forceRefresh = false)
        {
            AuthValidationChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool HasValidLegacyAuthKey(PlayerInfoClass player, string authKey)
        {
            string normalizedMac = AuthTools.NormalizeMacAddress(player.PIF_MacAddress);
            if (string.IsNullOrWhiteSpace(normalizedMac))
            {
                return false;
            }

            string expectedKey = AuthTools.EncodeAuthKey(normalizedMac);
            return string.Equals(authKey, expectedKey, StringComparison.CurrentCultureIgnoreCase);
        }

        public bool ApplyAuthKey(string encodedKey)
        {
            if (string.IsNullOrWhiteSpace(encodedKey))
            {
                return false;
            }

            if (TryParseAuthPayload(encodedKey) != null)
            {
                return false;
            }

            foreach (PlayerInfoClass player in g_PlayerInfoClassList)
            {
                if (player == null)
                {
                    continue;
                }

                string normalizedMac = AuthTools.NormalizeMacAddress(player.PIF_MacAddress);
                if (string.IsNullOrWhiteSpace(normalizedMac))
                {
                    continue;
                }

                string expected = AuthTools.EncodeAuthKey(normalizedMac);
                if (string.Equals(expected, encodedKey, StringComparison.CurrentCultureIgnoreCase))
                {
                    player.PIF_AuthKey = encodedKey;
                    SavePlayer(player);
                    return true;
                }
            }
            return false;
        }

        public int ApplyAuthKeys(IEnumerable<string> authKeys)
        {
            if (authKeys == null)
            {
                return 0;
            }
            int applied = 0;
            foreach (string rawKey in authKeys)
            {
                string key = rawKey?.Trim();
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }
                if (ApplyAuthKey(key))
                {
                    applied++;
                }
            }
            return applied;
        }

        private static bool IsLicenseHubAuthPayload(JObject payload)
        {
            if (payload == null)
            {
                return false;
            }

            return IsLicenseHubValidationMarker(payload);
        }

        private static bool IsLicenseHubValidationMarker(JObject payload)
        {
            string provider = ReadString(payload, "AuthProvider");
            string schema = ReadString(payload, "AuthSchema");
            string deviceId = ReadString(payload, "DeviceId");
            int version = ReadInt(payload, "AuthVersion");
            bool isValid = ReadBool(payload, "IsValid");

            return string.Equals(provider, "LicenseHub", StringComparison.OrdinalIgnoreCase)
                && string.Equals(schema, "ValidationResult", StringComparison.OrdinalIgnoreCase)
                && version >= 2
                && isValid
                && string.IsNullOrWhiteSpace(deviceId) == false;
        }

        private static JObject TryParseAuthPayload(string authPayload)
        {
            if (string.IsNullOrWhiteSpace(authPayload))
            {
                return null;
            }

            try
            {
                return JObject.Parse(authPayload);
            }
            catch
            {
                return null;
            }
        }

        private static string ReadString(JObject payload, string name)
        {
            return ReadToken(payload, name)?.ToString().Trim() ?? string.Empty;
        }

        private static int ReadInt(JObject payload, string name)
        {
            JToken token = ReadToken(payload, name);
            if (token == null)
            {
                return 0;
            }

            if (token.Type == JTokenType.Integer)
            {
                return token.Value<int>();
            }

            return int.TryParse(token.ToString().Trim(), out int value) ? value : 0;
        }

        private static bool ReadBool(JObject payload, string name)
        {
            JToken token = ReadToken(payload, name);
            if (token == null)
            {
                return false;
            }

            if (token.Type == JTokenType.Boolean)
            {
                return token.Value<bool>();
            }

            return bool.TryParse(token.ToString().Trim(), out bool value) && value;
        }

        private static JToken ReadToken(JObject payload, string name)
        {
            if (payload == null || string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            JToken token = payload[name];
            if (token != null)
            {
                return token;
            }

            JProperty property = payload.Properties()
                .FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            return property?.Value;
        }

        public List<string> GetAllAuthKeys()
        {
            return g_PlayerInfoClassList
                .Where(p => p != null
                    && string.IsNullOrWhiteSpace(p.PIF_AuthKey) == false
                    && TryParseAuthPayload(p.PIF_AuthKey) == null
                    && HasValidLegacyAuthKey(p, p.PIF_AuthKey))
                .Select(p => p.PIF_AuthKey)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public IEnumerable<PlayerInfoClass> GetOrderedPlayers()
        {
            return SortPlayers(g_PlayerInfoClassList);
        }

        private List<PlayerInfoClass> SortPlayers(IEnumerable<PlayerInfoClass> players)
        {
            return players?
                .Where(p => p != null)
                .OrderBy(p => p.PIF_Order <= 0 ? int.MaxValue : p.PIF_Order)
                .ThenBy(p => p.PIF_PlayerName, StringComparer.CurrentCultureIgnoreCase)
                .ToList() ?? new List<PlayerInfoClass>();
        }

        private static string NormalizePlayerName(string playerName)
        {
            return (playerName ?? string.Empty).Trim();
        }

        private static bool IsSamePlayerName(string left, string right)
        {
            return string.Equals(NormalizePlayerName(left), NormalizePlayerName(right), StringComparison.CurrentCultureIgnoreCase);
        }

    }

    public class PlayerInfoClass
    {
        public string PIF_PlayerName = string.Empty;
        public string PIF_IPAddress = string.Empty;
        [JsonProperty("TTInfo_Data03")]
        public string PIF_RemoteID = string.Empty;
        public string PIF_CurrentPlayList = string.Empty;
        public string PIF_DefaultPlayList = string.Empty;
        public bool PIF_IsLandScape = true;
        [JsonProperty("id")]
        public string PIF_GUID = string.Empty;
        public int PIF_Order = 0;
        [JsonIgnore]
        public string Id
        {
            get { return PIF_GUID; }
            set { PIF_GUID = value; }
        }
        public string PIF_OSName = string.Empty;
        public string PIF_MacAddress = string.Empty;
        [JsonProperty("command")]
        public string PendingCommand { get; set; } = string.Empty;
        public string PIF_AuthKey = string.Empty;
        //public string PIF_DataFileName_1 = string.Empty;  // 플레이어에 저장된 컨텐츠파일이름
        //public string PIF_DataFileName_2 = string.Empty;  // 월별 스케줄 파일이름
        //public string PIF_DataFileName_3 = string.Empty;  // 주간 스케줄 파일이름


        public PlayerInfoClass()
        {
            this.PIF_GUID = Guid.NewGuid().ToString();
        }

        public void CopyData(PlayerInfoClass pinfo)
        {
            this.PIF_PlayerName = pinfo.PIF_PlayerName;
            this.PIF_IPAddress = pinfo.PIF_IPAddress;
            this.PIF_RemoteID = pinfo.PIF_RemoteID;
            this.PIF_CurrentPlayList = pinfo.PIF_CurrentPlayList;
            this.PIF_DefaultPlayList = pinfo.PIF_DefaultPlayList;
            this.PIF_IsLandScape = pinfo.PIF_IsLandScape;
            this.PIF_GUID = pinfo.PIF_GUID;
            this.PIF_Order = pinfo.PIF_Order;
            this.PIF_OSName = pinfo.PIF_OSName;
            this.PIF_MacAddress = pinfo.PIF_MacAddress;
            this.PendingCommand = pinfo.PendingCommand;
            this.PIF_AuthKey = pinfo.PIF_AuthKey;
        }

        public void CleanDataField()
        {
            PIF_PlayerName = string.Empty;
            PIF_IPAddress = string.Empty;
            PIF_RemoteID = string.Empty;
            PIF_CurrentPlayList = string.Empty;
            PIF_DefaultPlayList = string.Empty;
            PIF_IsLandScape = true;
            PIF_GUID = string.Empty;
            PIF_Order = 0;
            PIF_OSName = string.Empty;
            PIF_MacAddress = string.Empty;
            PendingCommand = string.Empty;
            PIF_AuthKey = string.Empty;
        }
    }
}
