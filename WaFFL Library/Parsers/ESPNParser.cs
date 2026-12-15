using Microsoft.SqlServer.Server;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace WaFFL.Evaluation.Parsers
{
    public class ESPNParser
    {
        /// <summary />
        private readonly string WeekEventsUri = "https://sports.core.api.espn.com/v2/sports/football/leagues/nfl/seasons/{0}/types/2/weeks/{1}/events";

        /// <summary />
        private readonly string EventSummaryUri = "https://site.api.espn.com/apis/site/v2/sports/football/nfl/summary?event={0}";

        /// <summary />
        private IHttpClient httpClient;

        /// <summary />
        private FanastySeason context;

        /// <summary />
        private Action<string> callback;

        private bool completedGamesOnly;

        public ESPNParser(FanastySeason season, bool completedOnly, Action<string> callback, IHttpClient httpClient)
        {
            this.context = season;
            this.callback = callback;
            this.httpClient = httpClient;
            this.completedGamesOnly = completedOnly;
        }

        public HashSet<string> ActiveGames { get; } = new HashSet<string>();
        public HashSet<string> CompletedGames { get; } = new HashSet<string>();
        public Dictionary<string, DateTimeOffset> ScheduledGames { get; } = new Dictionary<string, DateTimeOffset>();

        /// <summary />
        public void ParseWeek(int week)
        {
            bool validWeek = week > 0 && week <= 18;
            if (validWeek)
            {
                if (this.callback != null)
                    this.callback($"Week {week} - Checking the NFL schedule...");

                try
                {
                    this.context.ClearAllPlayerGameLogs(week);

                    string weekEventsUri = string.Format(WeekEventsUri, this.context.Year, week);
                    ParseWeekGames(weekEventsUri, week);
                }
                finally
                {
                    this.context.LastUpdated = DateTime.Now;
                }
            }
            else
            {
                throw new InvalidOperationException("invalid week: " + week.ToString());
            }
        
        }

        private void ParseWeekGames(string weekEventsUri, int week)
        {
            string json = this.httpClient.DownloadString(weekEventsUri);
            JObject eventsPayload = JObject.Parse(json);

            var eventItems = eventsPayload["items"] as JArray;
            if (eventItems == null || eventItems.Count == 0)
            {
                throw new InvalidOperationException($"no events found in week {week}");
            }

            foreach (var eventItem in eventItems)
            {
                string eventRef = eventItem["$ref"].ToString();
                string eventId = ExtractEventId(eventRef);

                ParseGameEvent(eventId, week);
            }
        }

        private DateTimeOffset GetGameStartTime(JObject summary)
        {
            var gameTime = summary["header"]["competitions"][0]["status"]["type"]["detail"].ToString();
            string cleaned = Regex.Replace(gameTime, @"(\d+)(st|nd|rd|th)", "$1");

            if (cleaned.EndsWith("EDT"))
            {
                string format = "ddd, MMMM d 'at' h:mm tt 'EDT'";
                DateTime parsedDate = DateTime.ParseExact(cleaned, format, CultureInfo.InvariantCulture);
                TimeSpan edtOffset = TimeSpan.FromHours(-4);
                DateTimeOffset finalResult = new DateTimeOffset(parsedDate, edtOffset);
                return finalResult;

            }
            else if (cleaned.EndsWith("EST"))
            {
                string format = "ddd, MMMM d 'at' h:mm tt 'EST'";
                DateTime parsedDate = DateTime.ParseExact(cleaned, format, CultureInfo.InvariantCulture);
                TimeSpan edtOffset = TimeSpan.FromHours(-5);
                DateTimeOffset finalResult = new DateTimeOffset(parsedDate, edtOffset);
                return finalResult;
            }

            throw new InvalidOperationException("unknown date time format");
        }

        private void ParseGameEvent(string eventId, int week)
        {
            string summaryUri = string.Format(EventSummaryUri, eventId);
            string json = this.httpClient.DownloadString(summaryUri);
            JObject summary = JObject.Parse(json);

            var boxscoreJson = summary["boxscore"];

            var teams = boxscoreJson["teams"] as JArray;

            string team1 = teams[0]["team"]["displayName"].ToString();
            string team1Code = TeamConverter.ConvertToCode(team1);
            string team2 = teams[1]["team"]["displayName"].ToString();
            string team2Code = TeamConverter.ConvertToCode(team2);

            if (this.callback != null)
                this.callback($"Week {week} - {team1} vs {team2}");

            var gameState = summary["meta"]?["gameState"].ToString();
            if (gameState == "pre")  // "pre", "post", "in" for active
            {
                var gameStart = GetGameStartTime(summary);

                if (gameStart - DateTime.UtcNow > TimeSpan.FromMinutes(30))
                {
                    var dynamicCache = this.httpClient.GetService<ICacheTTL>();
                    dynamicCache?.PinLastRequestUntil(gameStart);
                }

                if (this.completedGamesOnly)
                {
                    var expirableCache = this.httpClient.GetService<IExpirableCache>();
                    expirableCache?.ExpireLastRequest();
                }

                this.ScheduledGames.Add(team1Code, gameStart);
                this.ScheduledGames.Add(team2Code, gameStart);

                // we hit a game that has not started, we will not parse it
                // there is no order, so we need to check all of them.
                return;
            }
            else if (gameState == "post")
            {
                var dynamicCache = this.httpClient.GetService<ICacheTTL>();
                // the game is over, we no longer need to keep caching,
                // lets freeze the cache until the end of the weekend.
                dynamicCache?.PinLastRequestUntil(DateTime.UtcNow.AddDays(7));

                this.CompletedGames.Add(team1Code);
                this.CompletedGames.Add(team2Code);
            }
            else if (gameState == "in")
            {
                this.ActiveGames.Add(team1Code);
                this.ActiveGames.Add(team2Code);

                if (this.completedGamesOnly)
                {
                    var expirableCache = this.httpClient.GetService<IExpirableCache>();
                    expirableCache?.ExpireLastRequest();

                    // if game is in progress, we won't process since 
                    // setting says completed games only.
                    return;
                }
            }

            ParseBoxscore(boxscoreJson, week);

            var teamsInGame = new TeamsInGame(this.context, team1Code, team2Code);
            this.context.CreateIndex();
            ParseScoringPlays(summary, week, teamsInGame);
            ParsePlayByPlay(summary, week, teamsInGame);
            this.context.DeleteIndex();
        }

        private void ParseScoringPlays(JObject summary, int week, TeamsInGame teamsInGame)
        {
            var scoringPlays = summary["scoringPlays"] as JArray;
            if (scoringPlays == null || scoringPlays.Count == 0)
            {
                return;
            }

            var parser = new ESPNScoringPlayParser(this.context, week, teamsInGame);
            parser.RecordScoringPlays(scoringPlays);
        }

        private void ParsePlayByPlay(JObject summary, int week, TeamsInGame teamsInGame)
        {
            var drives = summary["drives"]?["previous"] as JArray;
            if (drives == null || drives.Count == 0)
            {
                return;
            }

            var parser = new ESPNPlayByPlayParser(this.context, week, teamsInGame);
            parser.RecordPlayByPlay(summary);
        }

        private void ParseBoxscore(JToken boxscore, int week)
        {
            var players = boxscore["players"] as JArray;
            if (players == null)
            {
                throw new InvalidOperationException("no players found");
            }

            var teams = boxscore["teams"] as JArray;
            string teamName1 = teams[0]["team"]?["displayName"]?.ToString();
            string teamName2 = teams[1]["team"]?["displayName"]?.ToString();
            string teamCode1 = TeamConverter.ConvertToCode(teamName1);
            string teamCode2 = TeamConverter.ConvertToCode(teamName2);
            TeamsInGame teamsInGame = new TeamsInGame(this.context, teamCode1, teamCode2);

            for (int i = 0; i < players.Count; i++)
            {
                var teamPlayers = players[i];
                ParsePlayerStats(teamPlayers, week, teamsInGame);
            }

            ParseTeamDefenseStats(boxscore, week);
        }

        private void ParseTeamDefenseStats(JToken boxscore, int week)
        {
            var teams = boxscore["teams"] as JArray;
            if (teams == null || teams.Count < 2)
            {
                throw new InvalidOperationException("2 teams are expected");
            }

            string teamName1 = teams[0]["team"]?["displayName"]?.ToString();
            string teamName2 = teams[1]["team"]?["displayName"]?.ToString();
            string teamCode1 = TeamConverter.ConvertToCode(teamName1);
            string teamCode2 = TeamConverter.ConvertToCode(teamName2);
            if (string.IsNullOrEmpty(teamCode1) || string.IsNullOrEmpty(teamCode2))
            {
                throw new InvalidOperationException("team codes should not be null");
            }

            int sacksTeam1 = ParseTeamStatCount(teams[0], "sacksYardsLost", 0);
            int sacksTeam2 = ParseTeamStatCount(teams[1], "sacksYardsLost", 0);
            int fumblesTeam1 = ParseTeamStatCount(teams[0], "fumblesLost", 0);
            int fumblesTeam2 = ParseTeamStatCount(teams[1], "fumblesLost", 0);

            RecordDefenseTeamStats(teamCode1, teamCode2, sacksTeam2, fumblesTeam2, week);
            RecordDefenseTeamStats(teamCode2, teamCode1, sacksTeam1, fumblesTeam1, week);
        }

        private int ParseTeamStatCount(JToken teamData, string statName, int partIndex)
        {
            var statistics = teamData["statistics"] as JArray;
            if (statistics == null)
            {
                return 0;
            }

            foreach (var stat in statistics)
            {
                if (string.Equals(stat["name"]?.ToString(), statName, StringComparison.OrdinalIgnoreCase))
                {
                    string displayValue = stat["displayValue"]?.ToString();
                    if (string.IsNullOrWhiteSpace(displayValue))
                    {
                        return 0;
                    }

                    if (displayValue.Contains("-"))
                    {
                        string[] parts = displayValue.Split('-');
                        if (partIndex >= 0 && partIndex < parts.Length)
                        {
                            int value;
                            if (int.TryParse(parts[partIndex], out value))
                            {
                                return value;
                            }
                        }
                    }

                    int singleValue;
                    if (int.TryParse(displayValue, out singleValue))
                    {
                        return singleValue;
                    }
                }
            }

            return 0;
        }

        private void RecordDefenseTeamStats(string defenseTeamCode, string offenseTeamCode, int sacksAllowed, int fumblesLost, int week)
        {
            NFLTeam team = this.context.GetTeam(defenseTeamCode);
            NFLPlayer dstPlayer = this.context.GetPlayer(defenseTeamCode, p =>
            {
                p.Name = TeamConverter.ConvertToName(defenseTeamCode);
                p.Team = team;
                p.Position = FanastyPosition.DST;
            });

            Game game = dstPlayer.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                dstPlayer.GameLog.Add(game);
            }

            if (game.Defense == null)
            {
                game.Defense = new Defense();
            }

            if (game.Opponent == null)
            {
                game.Opponent = this.context.GetTeam(offenseTeamCode);
            }

            game.Defense.SACK += sacksAllowed;
            game.Defense.FUM += fumblesLost;
        }

        private void ParsePlayerStats(JToken teamData, int week, TeamsInGame teamsInGame)
        {
            var statistics = teamData["statistics"] as JArray;
            if (statistics == null)
            {
                return;
            }

            for (int i = 0; i < statistics.Count; i++)
            {
                var statGroup = statistics[i];
                string statName = statGroup["name"]?.ToString();

                string teamName = teamData["team"]["displayName"].ToString();
                string teamCode = TeamConverter.ConvertToCode(teamName);
                NFLTeam team = this.context.GetTeam(teamCode);

                NFLTeam opponent = teamsInGame.GetOther(team);

                if (statName == "passing")
                {
                    ParsePassingStats(statGroup, week, team, opponent);
                }
                else if (statName == "rushing")
                {
                    ParseRushingStats(statGroup, week, team, opponent);
                }
                else if (statName == "receiving")
                {
                    ParseReceivingStats(statGroup, week, team, opponent);
                }
                else if (statName == "fumbles")
                {
                    ParseFumbleStats(statGroup, week, team, opponent);
                }
                else if (statName == "kicking")
                {
                    ParseKickingStats(statGroup, week, team, opponent);
                }
                else if (statName == "interceptions")
                {
                    ParseInterceptionStats(statGroup, team, week, opponent);
                }
            }
        }

        private void ParsePassingStats(JToken statGroup, int week, NFLTeam team, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null || athletes == null)
            {
                throw new InvalidOperationException("no passing labels or atheletes found");
            }

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    throw new InvalidOperationException("athlete is null");
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    throw new InvalidOperationException("athlete id is null, this is not allowed");
                }

                RecordPassingStats(playerId, playerName, labels, stats, week, team, opponent);
            }
        }

        private void RecordPassingStats(string playerId, string playerName, JArray labels, JArray stats, int week, NFLTeam team, NFLTeam opponent)
        {
            NFLPlayer playerObj = this.context.GetPlayer(playerId, p =>
            {
                p.ESPNIdentifier = playerId;
                p.Name = playerName;
            });

            For.Player(playerObj)
               .CheckTeam(team)
               .CheckName(playerName).UpdateIfChanged();

            Game game = playerObj.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                playerObj.GameLog.Add(game);
            }

            if (game.Passing == null)
            {
                game.Passing = new Passing();
            }

            for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
            {
                string label = labels[i]?.ToString();
                var statValue = stats[i];

                if (label == null || statValue == null)
                {
                    throw new InvalidOperationException("passing label or value is not available.");
                }

                string rawValue = statValue.ToString();

                if (label == "C/ATT")
                {
                    var parts = rawValue.Split('/');
                    if (parts.Length == 2)
                    {
                        int completed;
                        int attempted;
                        if (int.TryParse(parts[0], out completed) && int.TryParse(parts[1], out attempted))
                        {
                            game.Passing.CMP = completed;
                            game.Passing.ATT = attempted;
                        }
                    }
                    continue;
                }

                if (label == "YDS")
                {
                    int yards;
                    if (int.TryParse(rawValue, out yards))
                    {
                        game.Passing.YDS = yards;
                    }
                    continue;
                }

                if (label == "TD")
                {
                    int touchdowns;
                    if (int.TryParse(rawValue, out touchdowns))
                    {
                        game.Passing.TD = touchdowns;
                    }
                    continue;
                }

                if (label == "INT")
                {
                    int interceptions;
                    if (int.TryParse(rawValue, out interceptions))
                    {
                        game.Passing.INT = interceptions;
                    }
                    continue;
                }
            }
        }

        private void ParseRushingStats(JToken statGroup, int week, NFLTeam team, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null || athletes == null)
            {
                throw new InvalidOperationException("no rushing labels or athletes found");
            }

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    throw new InvalidOperationException("rushing athlete is null");
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    throw new InvalidOperationException("rushing athlete id is null, this is not allowed");
                }

                RecordRushingStats(playerId, playerName, labels, stats, week, team, opponent);
            }
        }

        private void RecordRushingStats(string playerId, string playerName, JArray labels, JArray stats, int week, NFLTeam team, NFLTeam opponent)
        {
            NFLPlayer playerObj = this.context.GetPlayer(playerId, p =>
            {
                p.ESPNIdentifier = playerId;
                p.Name = playerName;
            });

            For.Player(playerObj)
               .CheckTeam(team)
               .CheckName(playerName).UpdateIfChanged();

            Game game = playerObj.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                playerObj.GameLog.Add(game);
            }

            if (game.Rushing == null)
            {
                game.Rushing = new Rushing();
            }

            for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
            {
                string label = labels[i]?.ToString();
                var statValue = stats[i];

                if (label == null || statValue == null)
                {
                    throw new InvalidOperationException("rushing label or value is not available.");
                }

                string rawValue = statValue.ToString();

                if (label == "CAR")
                {
                    int carries;
                    if (int.TryParse(rawValue, out carries))
                    {
                        game.Rushing.CAR = carries;
                    }
                    continue;
                }

                if (label == "YDS")
                {
                    int yards;
                    if (int.TryParse(rawValue, out yards))
                    {
                        game.Rushing.YDS = yards;
                    }
                    continue;
                }

                if (label == "TD")
                {
                    int touchdowns;
                    if (int.TryParse(rawValue, out touchdowns))
                    {
                        game.Rushing.TD = touchdowns;
                    }
                    continue;
                }

                if (label == "LONG")
                {
                    int longest;
                    if (int.TryParse(rawValue, out longest))
                    {
                        game.Rushing.LONG = longest;
                    }
                    continue;
                }
            }
        }

        private void ParseReceivingStats(JToken statGroup, int week, NFLTeam team, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null || athletes == null)
            {
                throw new InvalidOperationException("no receiving labels or athletes found");
            }

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    throw new InvalidOperationException("receiving athlete is null");
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    throw new InvalidOperationException("receiving athlete id is null, this is not allowed");
                }

                RecordReceivingStats(playerId, playerName, labels, stats, week, team, opponent);
            }
        }

        private void RecordReceivingStats(string playerId, string playerName, JArray labels, JArray stats, int week, NFLTeam team, NFLTeam opponent)
        {
            NFLPlayer playerObj = this.context.GetPlayer(playerId, p =>
            {
                p.ESPNIdentifier = playerId;
                p.Name = playerName;
            });

            For.Player(playerObj)
               .CheckTeam(team)
               .CheckName(playerName).UpdateIfChanged();

            Game game = playerObj.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                playerObj.GameLog.Add(game);
            }

            if (game.Receiving == null)
            {
                game.Receiving = new Receiving();
            }

            for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
            {
                string label = labels[i]?.ToString();
                var statValue = stats[i];

                if (label == null || statValue == null)
                {
                    throw new InvalidOperationException("receiving label or value is not available.");
                }

                string rawValue = statValue.ToString();

                if (label == "REC")
                {
                    int receptions;
                    if (int.TryParse(rawValue, out receptions))
                    {
                        game.Receiving.REC = receptions;
                    }
                    continue;
                }

                if (label == "YDS")
                {
                    int yards;
                    if (int.TryParse(rawValue, out yards))
                    {
                        game.Receiving.YDS = yards;
                    }
                    continue;
                }

                if (label == "TD")
                {
                    int touchdowns;
                    if (int.TryParse(rawValue, out touchdowns))
                    {
                        game.Receiving.TD = touchdowns;
                    }
                    continue;
                }

                if (label == "LONG")
                {
                    int longest;
                    if (int.TryParse(rawValue, out longest))
                    {
                        game.Receiving.LONG = longest;
                    }
                    continue;
                }
            }
        }

        private void ParseKickingStats(JToken statGroup, int week, NFLTeam team, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null || athletes == null)
            {
                throw new InvalidOperationException("no kicking labels or athletes found");
            }

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    throw new InvalidOperationException("kicking athlete is null");
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    throw new InvalidOperationException("kicking athlete id is null, this is not allowed");
                }

                RecordKickingStats(playerId, playerName, labels, stats, week, team, opponent);
            }
        }

        private void RecordKickingStats(string playerId, string playerName, JArray labels, JArray stats, int week, NFLTeam team, NFLTeam opponent)
        {
            NFLPlayer playerObj = this.context.GetPlayer(playerId, p =>
            {
                p.ESPNIdentifier = playerId;
                p.Name = playerName;
            });

            For.Player(playerObj)
               .CheckTeam(team)
               .CheckName(playerName).UpdateIfChanged();

            Game game = playerObj.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                playerObj.GameLog.Add(game);
            }

            if (game.Kicking == null)
            {
                game.Kicking = new Kicking();
            }

            for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
            {
                string label = labels[i]?.ToString();
                var statValue = stats[i];

                if (label == null || statValue == null)
                {
                    throw new InvalidOperationException("kicking label or value is not available.");
                }

                string rawValue = statValue.ToString();

                if (label == "FG")
                {
                    var parts = rawValue.Split('/');
                    if (parts.Length == 2)
                    {
                        int made;
                        int attempted;
                        if (int.TryParse(parts[0], out made) && int.TryParse(parts[1], out attempted))
                        {
                            game.Kicking.FGM = made;
                            game.Kicking.FGA = attempted;
                        }
                    }
                    continue;
                }

                if (label == "XP")
                {
                    var parts = rawValue.Split('/');
                    if (parts.Length == 2)
                    {
                        int made;
                        int attempted;
                        if (int.TryParse(parts[0], out made) && int.TryParse(parts[1], out attempted))
                        {
                            game.Kicking.XPM = made;
                            game.Kicking.XPA = attempted;
                        }
                    }
                    continue;
                }
            }
        }

        private void ParseFumbleStats(JToken statGroup, int week, NFLTeam team, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null || athletes == null)
            {
                throw new InvalidOperationException("no fumble labels or athletes found");
            }

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    throw new InvalidOperationException("fumble athlete is null");
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    throw new InvalidOperationException("fumble athlete id is null, this is not allowed");
                }

                RecordFumbleStats(playerId, playerName, labels, stats, week, team, opponent);
            }
        }

        private void RecordFumbleStats(string playerId, string playerName, JArray labels, JArray stats, int week, NFLTeam team, NFLTeam opponent)
        {
            NFLPlayer playerObj = this.context.GetPlayer(playerId, p =>
            {
                p.ESPNIdentifier = playerId;
                p.Name = playerName;
            });

            For.Player(playerObj)
               .CheckTeam(team)
               .CheckName(playerName).UpdateIfChanged();

            Game game = playerObj.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                playerObj.GameLog.Add(game);
            }

            if (game.Fumbles == null)
            {
                game.Fumbles = new Fumbles();
            }

            for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
            {
                string label = labels[i]?.ToString();
                var statValue = stats[i];

                if (label == null || statValue == null)
                {
                    throw new InvalidOperationException("fumble label or value is not available.");
                }

                string rawValue = statValue.ToString();

                if (label == "FUM")
                {
                    int fumbles;
                    if (int.TryParse(rawValue, out fumbles))
                    {
                        game.Fumbles.FUM = fumbles;
                    }
                    continue;
                }

                if (label == "LOST")
                {
                    int lost;
                    if (int.TryParse(rawValue, out lost))
                    {
                        game.Fumbles.LOST = lost;
                    }
                    continue;
                }
            }
        }

        private void ParseInterceptionStats(JToken statGroup, NFLTeam team, int week, NFLTeam opponent)
        {
            var labels = statGroup["labels"] as JArray;
            var athletes = statGroup["athletes"] as JArray;

            if (labels == null)
            {
                throw new InvalidOperationException("no interception labels found");
            }

            if (athletes == null || athletes.Count == 0)
            {
                return;
            }

            int interceptions = 0;
            int interceptionYards = 0;
            int interceptionTouchdowns = 0;

            foreach (var athleteEntry in athletes)
            {
                var athlete = athleteEntry["athlete"];
                if (athlete == null)
                {
                    continue;
                }

                string playerId = athlete["id"]?.ToString();
                string playerName = athlete["displayName"]?.ToString();
                var stats = athleteEntry["stats"] as JArray;

                if (string.IsNullOrEmpty(playerId) || stats == null)
                {
                    continue;
                }

                for (int i = 0; i < Math.Min(labels.Count, stats.Count); i++)
                {
                    string label = labels[i]?.ToString();
                    var statValue = stats[i];
                    if (label == null || statValue == null)
                    {
                        continue;
                    }

                    string rawValue = statValue.ToString();

                    if (label == "INT")
                    {
                        int value;
                        if (int.TryParse(rawValue, out value))
                        {
                            interceptions += value;
                        }
                    }
                    else if (label == "YDS")
                    {
                        int value;
                        if (int.TryParse(rawValue, out value))
                        {
                            interceptionYards += value;
                        }
                    }
                    else if (label == "TD")
                    {
                        int value;
                        if (int.TryParse(rawValue, out value))
                        {
                            interceptionTouchdowns += value;
                        }
                    }
                }
            }

            RecordInterceptionStats(team, week, interceptions, interceptionYards, interceptionTouchdowns, opponent);
        }

        private void RecordInterceptionStats(NFLTeam team, int week, int interceptions, int interceptionYards, int interceptionTouchdowns, NFLTeam opponent)
        {
            string teamCode = team.TeamCode;
            NFLPlayer dstPlayer = this.context.GetPlayer(teamCode, p =>
            {
                p.Name = TeamConverter.ConvertToName(teamCode);
                p.Position = FanastyPosition.DST;
                p.Team = team;
            });

            Game game = dstPlayer.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                dstPlayer.GameLog.Add(game);
            }

            if (game.Defense == null)
            {
                game.Defense = new Defense();
            }

            game.Defense.INT = interceptions;
            game.Defense.YDS_INT = interceptionYards;
            game.Defense.TD_INT = interceptionTouchdowns;
        }

        private string ExtractEventId(string eventRef)
        {
            // Extract event ID from reference like:
            // http://sports.core.api.espn.com/v2/sports/football/leagues/nfl/events/401872927?lang=en&region=us
            int lastSlash = eventRef.LastIndexOf('/');
            int questionMark = eventRef.IndexOf('?', lastSlash);

            if (lastSlash >= 0)
            {
                string id = questionMark > lastSlash 
                    ? eventRef.Substring(lastSlash + 1, questionMark - lastSlash - 1)
                    : eventRef.Substring(lastSlash + 1);
                return id;
            }

            return null;
        }
    }
}
