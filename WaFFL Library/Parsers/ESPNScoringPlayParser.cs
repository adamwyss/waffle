using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WaFFL.Evaluation.Parsers
{

    public class ESPNScoringPlayParser
    {
        public delegate void ParseHandler(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values);

        private const string NamePattern = @"[\w'.-]+(?: [\w'.-]+)*";

        private static readonly Dictionary<Regex, ParseHandler> tdscores = new Dictionary<Regex, ParseHandler>()
        {
            // td passes
            { new Regex(@"(" + NamePattern + @") (\d+) Yd pass from (" + NamePattern + @")", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownPass },
            { new Regex(@"(" + NamePattern + @") complete pass to (" + NamePattern + @") for (\d+) yards, lateral to (" + NamePattern + @") for (\d+) yards", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownPassLateral },

            // td rushes
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Rush", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownRun },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Run", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownRun },

            // td defense
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Fumble Return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownDefense },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Fumble Recovery", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownDefense },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Interception Return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownDefense },
            { new Regex(@"(" + NamePattern + @") Fumble Recovery in End Zone", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownDefenseEndzoneRecovery },
            { new Regex(@"(" + NamePattern + @") Fumble Recovery in the endzone", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownDefenseEndzoneRecovery },

            // td special teams
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Punt Return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Kickoff Return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd blocked punt return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd blocked field goal return", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Return of Blocked Punt", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Return of Blocked Field Goal", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
            { new Regex(@"(" + NamePattern + @") (\d+) Blocked Punt Recovery in End Zone", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.TouchdownSpecialTeams },
        };

        private static readonly Dictionary<Regex, ParseHandler> xp = new Dictionary<Regex, ParseHandler>()
        {
            { new Regex(@"\((" + NamePattern + @") Kick\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
            { new Regex(@"\((" + NamePattern + @") PAT Failed\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
            { new Regex(@"\((" + NamePattern + @") Run for Two-Point Conversion\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.ExtraPointRun },
            { new Regex(@"\((" + NamePattern + @") Pass to (" + NamePattern + @") for Two-Point Conversion\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.ExtraPointPass },
            { new Regex(@"\((" + NamePattern + @") PAT blocked\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
            { new Regex(@"\(Two-Point Pass Conversion Failed\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
            { new Regex(@"\(Two-Point Rush Conversion Failed\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
            { new Regex(@"\(Two-Point Run Conversion Failed\)", RegexOptions.Compiled | RegexOptions.IgnoreCase), null },
        };

        private static readonly Dictionary<Regex, ParseHandler> otherscores = new Dictionary<Regex, ParseHandler>()
        {
            // field goal
            { new Regex(@"(" + NamePattern + @") (\d+) Yd Field Goal", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.FieldGoal },

            // safety
            { new Regex(@"(" + NamePattern + @") Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },
            { new Regex(@"^Team Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },
            { new Regex(@"Offensive Holding enforced in end zone for a Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },
            { new Regex(@"Defensive Holding in Endzone for Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },
            { new Regex(@"Penalty (" + NamePattern + @") Intentional Grounding for Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },
            { new Regex(@"(" + NamePattern + @") Sacked by (" + NamePattern + @") For (\d+) Yd Loss for Safety", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.Safety },

            // defensive XP
            { new Regex(@"(" + NamePattern + @") Defensive PAT Conversion", RegexOptions.Compiled | RegexOptions.IgnoreCase), ESPNScoringPlayHandler.DefenseExtraPoint },
        };

        private readonly FanastySeason season;
        private readonly int week;
        private readonly TeamsInGame teamsInGame;

        public ESPNScoringPlayParser(FanastySeason season, int week, TeamsInGame teamsInGame)
        {
            this.season = season;
            this.week = week;
            this.teamsInGame = teamsInGame;
        }

        public void RecordScoringPlays(JArray scoringPlays)
        {
            if (scoringPlays == null || scoringPlays.Count == 0)
            {
                return;
            }

            foreach (var scoringPlay in scoringPlays)
            {
                string text = scoringPlay["text"]?.ToString();
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                ProcessScoringPlay(scoringPlay, text);
            }
        }

        private void ProcessScoringPlay(JToken scoringPlay, string text)
        {
            NFLTeam scoringTeam = GetScoringTeam(scoringPlay);

            bool success = TryMatchingScoringHandler(tdscores, text, scoringTeam, () =>
            {
                bool xpsuccess = TryMatchingScoringHandler(xp, text, scoringTeam);
                if (!xpsuccess)
                {
                    // happens with a TD wins the game
                    Console.WriteLine("NO-XP FOUND: {0}", text);
                }
            });

            if (success)
            {
                return;
            }

            success = TryMatchingScoringHandler(otherscores, text, scoringTeam);

            if (success)
            {
                return;
            }

            Console.WriteLine("UNKNOWN-SCORE: {0}", text);
        }

        private bool TryMatchingScoringHandler(Dictionary<Regex, ParseHandler> actions, string text, NFLTeam scoringTeam, Action followup = null)
        {
            foreach (var set in actions)
            {
                Match match = set.Key.Match(text);
                if (match.Success)
                {
                    int count = match.Groups.Count;
                    string[] values = new string[count - 1];
                    for (int i = 1; i < count; i++)
                    {
                        values[i - 1] = match.Groups[i].Value.Trim();
                    }

                    set.Value?.Invoke(this.season, this.week, this.teamsInGame, scoringTeam, values);
                    followup?.Invoke();
                    return true;
                }
            }

            return false;
        }

        private NFLTeam GetScoringTeam(JToken scoringPlay)
        {
            var scoringTeam = scoringPlay["team"];
            string displayName = scoringTeam["displayName"]?.ToString();
            string teamCode = TeamConverter.ConvertToCode(displayName);

            NFLTeam team = this.season.GetTeam(teamCode);
            return team;
        }
    }

    public static class ESPNScoringPlayHandler
    {
        public static ESPNScoringPlayParser.ParseHandler TouchdownPass = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownPass);
        public static ESPNScoringPlayParser.ParseHandler TouchdownPassLateral = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownPassLateral);
        public static ESPNScoringPlayParser.ParseHandler TouchdownRun = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownRun);
        public static ESPNScoringPlayParser.ParseHandler FieldGoal = new ESPNScoringPlayParser.ParseHandler(HandleFieldGoal);
        public static ESPNScoringPlayParser.ParseHandler ExtraPointRun = new ESPNScoringPlayParser.ParseHandler(HandleExtraPointRun);
        public static ESPNScoringPlayParser.ParseHandler ExtraPointPass = new ESPNScoringPlayParser.ParseHandler(HandleExtraPointPass);
        public static ESPNScoringPlayParser.ParseHandler TouchdownDefense = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownDefense);
        public static ESPNScoringPlayParser.ParseHandler TouchdownSpecialTeams = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownSpecialTeams);
        public static ESPNScoringPlayParser.ParseHandler Safety = new ESPNScoringPlayParser.ParseHandler(HandleSafety);
        public static ESPNScoringPlayParser.ParseHandler TouchdownDefenseEndzoneRecovery = new ESPNScoringPlayParser.ParseHandler(HandleTouchdownDefenseEndzoneRecovery);
        public static ESPNScoringPlayParser.ParseHandler DefenseExtraPoint = new ESPNScoringPlayParser.ParseHandler(HandleDefenseExtraPoint);
        

        private static void HandleTouchdownPass(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 3);

            var receiver = FindPlayerByName(season, values[0]);
            var passer = FindPlayerByName(season, values[2]);
            int distance = int.Parse(values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var wr = GetOrCreateGameReceiving(receiver, week, opponent);
            AddTouchdownYards(wr, distance);
            var qb = GetOrCreateGamePassing(passer, week, opponent);
            AddTouchdownYards(qb, distance);
        }

        private static void HandleTouchdownPassLateral(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 5);

            var passer = FindPlayerByName(season, values[0]);
            //var receiver = FindPlayerByName(season, values[1]);
            int passdistance = int.Parse(values[2]);
            var scorer = FindPlayerByName(season, values[3]);
            int tddistance = int.Parse(values[4]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var wr = GetOrCreateGameReceiving(scorer, week, opponent);
            AddTouchdownYards(wr, tddistance);
            var qb = GetOrCreateGamePassing(passer, week, opponent);
            AddTouchdownYards(qb, passdistance + tddistance);
        }

        private static void HandleTouchdownRun(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 2);

            var runner = FindPlayerByName(season, values[0]);
            int distance = int.Parse(values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var rb = GetOrCreateGameRushing(runner, week, opponent);
            AddTouchdownYards(rb, distance);
        }

        private static void HandleFieldGoal(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 2);

            var kicker = FindPlayerByName(season, values[0]);
            int distance = int.Parse(values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var k = GetOrCreateGameKicking(kicker, week, opponent);
            AddFieldGoalYards(k, distance);
        }

        private static void HandleExtraPointRun(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 1);

            var runner = FindPlayerByName(season, values[0]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var rb = GetOrCreateGameRushing(runner, week, opponent);
            rb.TWO_PT_CONV++;
        }

        private static void HandleExtraPointPass(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 2);

            var passer = FindPlayerByName(season, values[0]);
            var receiver = FindPlayerByName(season, values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var c = GetOrCreateGameReceiving(receiver, week, opponent);
            c.TWO_PT_CONV++;

            var p = GetOrCreateGamePassing(passer, week, opponent);
            p.TWO_PT_CONV++;
        }

        private static void HandleTouchdownDefense(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 2);

            var distance = int.Parse(values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(scoringTeam.TeamCode));
            var d = GetOrCreateGameDefense(dst, week, opponent);

            AddTouchdownYards(d, distance);
        }

        private static void HandleTouchdownSpecialTeams(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            AssertParametersLength(values, 2);

            var distance = int.Parse(values[1]);

            var opponent = teamsInGame.GetOther(scoringTeam);

            var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(scoringTeam.TeamCode));
            var d = GetOrCreateGameDefense(dst, week, opponent);

            AddSpecialTeamsTouchdownYards(d, distance);
        }

        private static void HandleSafety(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            var opponent = teamsInGame.GetOther(scoringTeam);

            var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(opponent.TeamCode));
            var d = GetOrCreateGameDefense(dst, week, scoringTeam);
            d.SAFETY++;
        }

        private static void HandleTouchdownDefenseEndzoneRecovery(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            var opponent = teamsInGame.GetOther(scoringTeam);

            var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(scoringTeam.TeamCode));
            var d = GetOrCreateGameDefense(dst, week, opponent);

            // fumbles in endzone and recovered in endzone by defense get 1 yard
            AddTouchdownYards(d, 1);
        }

        private static void HandleDefenseExtraPoint(FanastySeason season, int week, TeamsInGame teamsInGame, NFLTeam scoringTeam, string[] values)
        {
            var opponent = teamsInGame.GetOther(scoringTeam);

            var dst = season.GetPlayerByIndex(TeamConverter.ConvertToName(scoringTeam.TeamCode));
            var d = GetOrCreateGameDefense(dst, week, opponent);

            d.XP++;
        }

        private static NFLPlayer FindPlayerByName(FanastySeason season, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return season.GetPlayerByIndex(name.Trim());
        }

        private static void AddTouchdownYards(Passing passing, int yards)
        {
            if (passing.TD_YDS == null)
            {
                passing.TD_YDS = new List<int>();
            }

            passing.TD_YDS.Add(yards);
        }

        private static void AddTouchdownYards(Rushing rushing, int yards)
        {
            if (rushing.TD_YDS == null)
            {
                rushing.TD_YDS = new List<int>();
            }

            rushing.TD_YDS.Add(yards);
        }

        private static void AddTouchdownYards(Receiving receiving, int yards)
        {
            if (receiving.TD_YDS == null)
            {
                receiving.TD_YDS = new List<int>();
            }

            receiving.TD_YDS.Add(yards);
        }

        private static void AddFieldGoalYards(Kicking kicking, int yards)
        {
            if (kicking.FG_YDS == null)
            {
                kicking.FG_YDS = new List<int>();
            }

            kicking.FG_YDS.Add(yards);
        }

        private static void AddTouchdownYards(Defense defense, int yards)
        {
            if (defense.TD_YDS == null)
            {
                defense.TD_YDS = new List<int>();
            }

            defense.TD_YDS.Add(yards);
        }

        private static void AddSpecialTeamsTouchdownYards(Defense defense, int yards)
        {
            if (defense.TD_ST_YDS == null)
            {
                defense.TD_ST_YDS = new List<int>();
            }

            defense.TD_ST_YDS.Add(yards);
        }

        private static Passing GetOrCreateGamePassing(NFLPlayer player, int week, NFLTeam opponent)
        {
            var game = GetOrCreateGame(player, week, opponent);
            if (game == null)
            {
                return null;
            }

            if (game.Passing == null)
            {
                game.Passing = new Passing();
            }

            return game.Passing;
        }

        private static Rushing GetOrCreateGameRushing(NFLPlayer player, int week, NFLTeam opponent)
        {
            var game = GetOrCreateGame(player, week, opponent);
            if (game.Rushing == null)
            {
                game.Rushing = new Rushing();
            }

            return game.Rushing;
        }

        private static Receiving GetOrCreateGameReceiving(NFLPlayer player, int week, NFLTeam opponent)
        {
            var game = GetOrCreateGame(player, week, opponent);
            if (game.Receiving == null)
            {
                game.Receiving = new Receiving();
            }

            return game.Receiving;
        }

        private static Kicking GetOrCreateGameKicking(NFLPlayer player, int week, NFLTeam opponent)
        {
            var game = GetOrCreateGame(player, week, opponent);
            if (game.Kicking == null)
            {
                game.Kicking = new Kicking();
            }

            return game.Kicking;
        }

        private static Defense GetOrCreateGameDefense(NFLPlayer player, int week, NFLTeam opponent)
        {
            var game = GetOrCreateGame(player, week, opponent);
            if (game.Defense == null)
            {
                game.Defense = new Defense();
            }

            return game.Defense;
        }

        private static Game GetOrCreateGame(NFLPlayer player, int week, NFLTeam opponent)
        {
            Game game = player.GameLog.SingleOrDefault(g => g.Week == week);
            if (game == null)
            {
                game = new Game();
                game.Week = week;
                game.Opponent = opponent;
                player.GameLog.Add(game);
            }

            return game;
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
