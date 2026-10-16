using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace WaFFL.Evaluation
{
    /// <summary />
    [Serializable]
    public class FanastySeason
    {
        /// <summary />
        private Dictionary<string, NFLPlayer> playerCache = new Dictionary<string, NFLPlayer>();

        /// <summary />
        private Dictionary<string, NFLTeam> teamCache = new Dictionary<string, NFLTeam>();

        /// <summary />
        private Dictionary<string, NFLPlayer> nameIndex;

        /// <summary />
        public FanastySeason()
        {
        }

        /// <summary />
        public int Year { get; set; }

        /// <summary />
        public DateTime LastUpdated { get; set; }

        /// <summary />
        public PositionBaseline ReplacementValue { get; set; }

        /// <summary>
        /// Finds player by ID or creates a new player reference with the specified initialization.
        /// </summary>
        public NFLPlayer GetPlayer(string uuid, Action<NFLPlayer> initializer = null)
        {
            NFLPlayer player;

            bool exists = this.playerCache.TryGetValue(uuid, out player);
            if (!exists && initializer != null)
            {
                // create the player and update the cache
                player = new NFLPlayer(uuid);
                this.playerCache.Add(uuid, player);
                initializer(player);
            }

            return player;
        }

        /// <summary />
        public IEnumerable<NFLPlayer> GetAllPlayers()
        {
            var query = from p in this.playerCache.Values
                        select p;
            return query.ToArray();
        }

        /// <summary />
        public IEnumerable<NFLPlayer> GetAll(params FanastyPosition[] positions)
        {
            var cache = new HashSet<FanastyPosition>(positions);

            var query = from p in this.GetAllPlayers()
                        where cache.Contains(p.GetPositionOrBestGuess())
                        select p;
            return query.ToArray();
        }

        /// <summary />
        public NFLTeam GetTeam(string code)
        {
            code = code.Trim();

            NFLTeam team;

            bool exists = this.teamCache.TryGetValue(code, out team);
            if (!exists)
            {
                // create the team and update the cache
                team = new NFLTeam(code);
                this.teamCache.Add(code, team);
            }

            return team;
        }

        /// <summary />
        public IEnumerable<NFLTeam> GetAllTeams()
        {
            var query = from t in this.teamCache.Values
                        select t;
            return query.ToArray();
        }

        /// <summary />
        public void ClearAllPlayerGameLogs()
        {
            foreach (NFLPlayer player in this.playerCache.Values)
            {
                player.GameLog.Clear();
            }
        }

        /// <summary />
        public void ClearAllPlayerGameLogs(int week)
        {
            foreach (NFLPlayer player in this.playerCache.Values)
            {
                var games = player.GameLog.Where(x => x.Week == week).ToArray();
                foreach (Game g in games)
                {
                    player.GameLog.Remove(g);
                }
            }
        }

        /// <summary />
        public void CreateIndex()
        {
            if (this.nameIndex != null)
            {
                throw new InvalidOperationException("Index already exists.  Call DeleteIndex before CreateIndex.");
            }

            this.nameIndex = this.playerCache.Values.ToDictionary(p => p.Name);
            foreach (var player in this.playerCache.Values)
            {
                if (player.ESPNIdentifier != null)
                {
                    this.nameIndex.Add(player.ESPNIdentifier, player);
                }

                if (HasSuffix(player.Name))
                {
                    // when handling scoring data, the suffix's are sometime left off.
                    var cleanName = CleanNameSuffix(player.Name);
                    this.nameIndex.Add(cleanName, player);
                }

                if (player.GameLog.Any(g => g.Kicking != null))
                {
                    // when parsing play by play data, it is tracked as "Rob Smith" is recorded as "R.Smith"
                    // we need to load kickers for processing missed field goals.
                    var name = FormatPlayerNameWithFirstInitial(player.Name);
                    if (this.nameIndex.ContainsKey(name))
                    {
                        Console.WriteLine("ERROR: Unable to index {0}", name);
                    }
                    else
                    {
                        this.nameIndex.Add(name, player);
                    }
                }
            }
        }

        private static readonly string SuffixPattern = @"[,\s]+\b(Jr|Sr|III)\.?\s*$";

        public static bool HasSuffix(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            return Regex.IsMatch(name, SuffixPattern, RegexOptions.IgnoreCase);
        }

        public static string CleanNameSuffix(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            return Regex.Replace(name, SuffixPattern, "", RegexOptions.IgnoreCase).Trim();
        }

        public static string FormatPlayerNameWithFirstInitial(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                return fullName;

            string cleanedName = CleanNameSuffix(fullName);

            string[] parts = cleanedName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 2)
            {
                char firstInitial = char.ToUpper(parts[0][0]);
                string lastName = string.Join(" ", parts, 1, parts.Length - 1);
                return $"{firstInitial}.{lastName}";
            }

            return cleanedName;
        }

        /// <summary />
        public void DeleteIndex()
        {
            this.nameIndex = null;
        }

        /// <summary />
        public NFLPlayer GetPlayerByIndex(string name)
        {
            if (this.nameIndex == null)
            {
                throw new InvalidOperationException("Index does not exist.  Call CreateIndex before GetPlayerByIndex.");
            }

            NFLPlayer player;
            bool exists = this.nameIndex.TryGetValue(name, out player);
            if (!exists)
            {
                // apparently a player can score, but never be in the listing...
                // at this point, we don't have and id, page url or anything but a name.
                // create an empty element, but don't add it to the season.
                return new NFLPlayer("fake");
                throw new InvalidOperationException("Player with specified name does not exist.");
            }

            return player;
        }
    }
}
