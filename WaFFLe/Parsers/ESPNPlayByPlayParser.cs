using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace WaFFL.Evaluation.Parsers
{
    public class ESPNPlayByPlayParser
    {
        public delegate void ParseHandler(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam offensiveTeam, string[] values);

        private static readonly Dictionary<Regex, ParseHandler> nonScores = new Dictionary<Regex, ParseHandler>()
        {
            { new Regex(@"^([\w'.-]+) (\d+) yard field goal is No Good", RegexOptions.Compiled | RegexOptions.IgnoreCase), PlayByPlayHandlers.FieldGoalMiss },
            { new Regex(@"^([\w'.-]+) (\d+) yard field goal is BLOCKED", RegexOptions.Compiled | RegexOptions.IgnoreCase), PlayByPlayHandlers.FieldGoalBlock },
            { new Regex(@"^([\w'.-]+) punt is BLOCKED", RegexOptions.Compiled | RegexOptions.IgnoreCase), PlayByPlayHandlers.PuntBlock },
            { new Regex(@"([\w'.-]+) extra point is Blocked", RegexOptions.Compiled | RegexOptions.IgnoreCase), PlayByPlayHandlers.ExtraPointBlock },

            // not yet handled - too rare to understand if this will be the text used. handle in code -- dst.XP++
            // B.Irving left end for 1 yard, TOUCHDOWN.C.McLaughlin extra point is Blocked (I.Rodgers), Center-Z.Triner, Holder-T.Gill. DEFENSIVE TWO-POINT ATTEMPT. K.Ringo recovered the blocked kick. ATTEMPT SUCCEEDS.
        };

        private readonly FanastySeason season;
        private readonly int week;
        private readonly TeamsInGame teamsInGame;

        public ESPNPlayByPlayParser(FanastySeason season, int week, TeamsInGame teamsInGame)
        {
            this.season = season;
            this.week = week;
            this.teamsInGame = teamsInGame;
        }

        public void RecordPlayByPlay(JObject summary)
        {
            var drives = summary["drives"]?["previous"] as JArray;
            if (drives == null || drives.Count == 0)
            {
                return;
            }

            foreach (var drive in drives)
            {
                var plays = drive["plays"] as JArray;
                if (plays == null || plays.Count == 0)
                {
                    continue;
                }

                NFLTeam offensiveTeam = GetOffensiveTeam(drive);
                foreach (var play in plays)
                {
                    string text = play["text"]?.ToString().Trim();
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }
                    if (text.EndsWith("No Play."))
                    {
                        // penalties result in no play, we want to ignore these
                        continue;
                    }

                    Process(text, offensiveTeam);
                }
            }
        }

        private void Process(string playText, NFLTeam offensiveTeam)
        {
            TryMatchingScoringHandler(nonScores, playText, offensiveTeam);
        }

        private bool TryMatchingScoringHandler(Dictionary<Regex, ParseHandler> actions, string text, NFLTeam offensiveTeam, Action followup = null)
        {
            foreach (var set in actions)
            {
                Match match = set.Key.Match(text);
                if (match.Success)
                {
                    int count = match.Groups.Count;
                    string[] captures = new string[count - 1];
                    for (int i = 1; i < count; i++)
                    {
                        captures[i - 1] = match.Groups[i].Value.Trim();
                    }

                    set.Value?.Invoke(this.season, this.week, this.teamsInGame, offensiveTeam, captures);
                    followup?.Invoke();
                    return true;
                }
            }

            return false;
        }

        private NFLTeam GetOffensiveTeam(JToken drive)
        {
            var driveTeam = drive["team"];
            string displayName = driveTeam["displayName"]?.ToString();
            var teamCode = TeamConverter.ConvertToCode(displayName);

            NFLTeam team = this.season.GetTeam(teamCode);
            return team;
        }

        private static class PlayByPlayHandlers
        {
            public static readonly ParseHandler FieldGoalMiss = new ParseHandler(HandleFieldGoalMiss);
            public static readonly ParseHandler FieldGoalBlock = new ParseHandler(HandleFieldGoalBlock);
            public static readonly ParseHandler ExtraPointBlock = new ParseHandler(HandleExtraPointBlock);
            public static readonly ParseHandler PuntBlock = new ParseHandler(HandlePuntBlock);

            private static void HandleFieldGoalMiss(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam offensiveTeam, string[] values)
            {
                AssertParametersLength(values, 2);

                var kicker = season.GetPlayerByIndex(values[0]);
                int distance = int.Parse(values[1]);

                NFLTeam opponent = teamsInGame.GetOther(offensiveTeam);

                var k = GetOrCreateGameKicking(kicker, week, opponent);
                AddFieldGoalMissYards(k, distance);
            }

            private static void HandleFieldGoalBlock(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam offensiveTeam, string[] values)
            {
                AssertParametersLength(values, 2);

                var kicker = season.GetPlayerByIndex(values[0]);
                int distance = int.Parse(values[1]);

                NFLTeam opponent = teamsInGame.GetOther(offensiveTeam);

                var k = GetOrCreateGameKicking(kicker, week, opponent);
                AddFieldGoalMissYards(k, distance);
                
                var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(opponent.TeamCode));
                var d = GetOrCreateGameDefense(dst, week, offensiveTeam);
                d.BLK++;
            }

            private static void HandleExtraPointBlock(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam offensiveTeam, string[] values)
            {
                NFLTeam opponent = teamsInGame.GetOther(offensiveTeam);

                var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(opponent.TeamCode));
                var d = GetOrCreateGameDefense(dst, week, offensiveTeam);
                d.BLK++;
            }

            private static void HandlePuntBlock(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam offensiveTeam, string[] values)
            {
                NFLTeam opponent = teamsInGame.GetOther(offensiveTeam);

                var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(opponent.TeamCode));
                var d = GetOrCreateGameDefense(dst, week, offensiveTeam);
                d.BLK++;
            }

            private static Kicking GetOrCreateGameKicking(NFLPlayer player, int week, NFLTeam opponent)
            {
                Game game = player.GameLog.SingleOrDefault(g => g.Week == week);
                if (game == null)
                {
                    game = new Game();
                    game.Week = week;
                    game.Opponent = opponent;
                    player.GameLog.Add(game);
                }

                if (game.Kicking == null)
                {
                    game.Kicking = new Kicking();
                }

                return game.Kicking;
            }

            private static Defense GetOrCreateGameDefense(NFLPlayer player, int week, NFLTeam opponent)
            {
                Game game = player.GameLog.SingleOrDefault(g => g.Week == week);
                if (game == null)
                {
                    game = new Game();
                    game.Week = week;
                    game.Opponent = opponent;
                    player.GameLog.Add(game);
                }

                if (game.Defense == null)
                {
                    game.Defense = new Defense();
                }

                return game.Defense;
            }

            private static void AddFieldGoalMissYards(Kicking kicking, int yards)
            {
                if (kicking.FG_MISS_YDS == null)
                {
                    kicking.FG_MISS_YDS = new List<int>();
                }

                kicking.FG_MISS_YDS.Add(yards);
            }

            private static void AssertParametersLength(string[] values, int expectedLength)
            {
                if (values == null)
                {
                    throw new ArgumentNullException("Handler was provided null parameters");
                }

                if (values.Length != expectedLength)
                {
                    throw new ArgumentException($"Handler was provided {values.Length} parameters. expected: {expectedLength}");
                }
            }
        }
    }
}
