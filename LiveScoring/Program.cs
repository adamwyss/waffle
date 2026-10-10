using Scriban;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Markup;
using WaFFL.Evaluation;
using WaFFL.Evaluation.Parsers;

namespace WaFFL
{
    internal class Program
    {
        private const string TemplateFilename = "original-template.scriban";

        static void Main(string[] args)
        {
            string filePath = null;
            string templateFilename = TemplateFilename;
            bool processStart = false;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--output", StringComparison.OrdinalIgnoreCase))
                {
                    processStart = false;
                    if (i + 1 < args.Length)
                    {
                        i += 1;
                        filePath = args[i];
                    }
                }
                else if (args[i].Equals("--launch", StringComparison.OrdinalIgnoreCase))
                {
                    processStart = true;
                    if (i + 1 < args.Length)
                    {
                        i += 1;
                        filePath = args[i];
                    }
                }
                else if (args[i].Equals("--template", StringComparison.OrdinalIgnoreCase))
                {
                    processStart = true;
                    if (i + 1 < args.Length)
                    {
                        i += 1;;
                        templateFilename = args[i] + "-template.scriban";
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                Console.WriteLine("Error: Missing required output file path.");
                Console.WriteLine("Usage: WaFFLScore.exe --output <file_path>");
                return;
            }

            var schedule = new WaFFL.Evaluation.Parsers.NflSchedule();
            var week = schedule.GetCurrentNflWeek();

            FanastySeason season = new FanastySeason() { Year = Global.YEAR };
            WaFFLPersister.TryLoadSeason(@"C:\Users\adwyss\OneDrive - Microsoft\Documents\WaFFL\waffl-ESPN.fanastyseason2026", out season, out var ignore);

            var overrides = new List<Override>
            {
                new Override("/events", TimeSpan.FromDays(1)),
            };
            var client = new DynamicTTLHttpCache(new HttpDelay(new HttpClient(), 200, 400), TimeSpan.FromMinutes(25), overrides);
            var parser = new WaFFL.Evaluation.Parsers.ESPNParser(season, false, null, client);
            parser.ParseWeek(week);

            var active = parser.ActiveGames;
            var completed = parser.CompletedGames;
            var scheduled = parser.ScheduledGames;

            foreach (var player in season.GetAllPlayers())
            {
                if (player.Position == FanastyPosition.UNKNOWN)
                {
                    var pos = NFLPlayerInfoLoader.Instance.GetPositionESPN(player.Identifier);
                    player.Position = pos;
                }
                else if (player.Position == FanastyPosition.DST)
                {
                    var code = NFLPlayerInfoLoader.Instance.GetEspnId(player.Identifier);
                    player.ESPNIdentifier = code;
                }
            }

            var model = BuildModel(week, season, active, completed, scheduled);
            var templatePath = GetTemplatePath(templateFilename);
            var templateContent = File.ReadAllText(templatePath);
            var template = Template.Parse(templateContent);
            var rendered = template.Render(model);

            File.WriteAllText(filePath, rendered);
            if (processStart)
                Process.Start(filePath);
            Console.WriteLine($"Successfully wrote to: {filePath}");
        }

        private static object BuildModel(int week, FanastySeason season, HashSet<string> activeGames, HashSet<string> completedGames, Dictionary<string, DateTimeOffset> scheduledGames)
        {
            var fanasty = new ESPNFanastyParser();
            var matches = new List<object>();

            string currentDateTime = DateTime.Now.ToString("MMM d, h:mmtt");

            season.CreateIndex();
            try
            {
                foreach (var matchup in fanasty.GameForWeek(week))
                {
                    var awayPlayers = GetPlayers(season, matchup.AwayLineup);
                    var homePlayers = GetPlayers(season, matchup.HomeLineup);

                    matches.Add(new
                    {
                        Away = BuildTeamModel(awayPlayers, matchup.Away.Code, week, activeGames, completedGames, scheduledGames),
                        Home = BuildTeamModel(homePlayers, matchup.Home.Code, week, activeGames, completedGames, scheduledGames)
                    });
                }
            }
            finally
            {
                season.DeleteIndex();
            }

            return new
            {
                Week = week,
                CurrentDateTime = currentDateTime,
                Matches = matches
            };
        }

        private static object BuildTeamModel(IEnumerable<NFLPlayer> players, string team, int week, HashSet<string> activeGames, HashSet<string> completedGames, Dictionary<string, DateTimeOffset> scheduledGames)
        {
            var lineupPlayers = players.ToList();

            var points = lineupPlayers
                .SelectMany(p => p.GameLog)
                .Where(g => g.Week == week)
                .Sum(g => g.GetFanastyPoints());

            var completed = lineupPlayers.All(p => completedGames.Contains(p.Team.TeamCode));

            return new
            {
                Code = team,
                Score = points,
                Completed = completed,
                Players = lineupPlayers.Select(p => BuildPlayerModel(p, week, activeGames.Contains(p.Team.TeamCode), GetGameTime(p, scheduledGames))).ToList()
            };
        }

        public static DateTimeOffset GetGameTime(NFLPlayer player, Dictionary<string, DateTimeOffset> scheduledGames)
        {
            var teamCode = player.Team.TeamCode;
            bool exists = scheduledGames.TryGetValue(teamCode, out DateTimeOffset gameTime);
            if (exists)
            {
                return gameTime;
            }

            return default;
        }

        private static object BuildPlayerModel(NFLPlayer player, int week, bool inActiveGame, DateTimeOffset gameTime)
        {
            var pos = player.GetPositionOrBestGuess().ToString();
            var name = player.Name;
            var shortname = GenerateShortenName(name, player.Position == FanastyPosition.DST);

            var game = player.GameLog.SingleOrDefault(g => g.Week == week);
            if (game != null)
            {
                var points = game.GetFanastyPoints();
                var details = game.GetFanastyPointsDetails();
                if (details == "DNP" && inActiveGame)
                {
                    details = "...";
                }

                return new
                {
                    Position = pos,
                    Name = name,
                    ShortName = shortname,
                    Points = points,
                    Detail = details,
                    Highlighted = inActiveGame,
                    HasPoints = true,
                };
            }

            string gameTimeStr = "";
            if (gameTime != default)
            {
                // Sun 10:00 AM, Mon 5:15 PM, etc
                gameTimeStr = gameTime.ToString("ddd h:mm tt", CultureInfo.InvariantCulture);
            }

            // these players do 
            return new
            {
                Position = pos,
                Name = name,
                ShortName = shortname,
                Points = "--",
                Detail = inActiveGame ? "..." : gameTimeStr,    
                Highlighted = inActiveGame,
                HasPoints = false
            };
        }

        private static string GenerateShortenName(string name, bool isDST)
        {
            if (isDST)
            {
                return name.Split(' ').Last();
            }

            return FanastySeason.FormatPlayerNameWithFirstInitial(name);
        }

        private static string GetTemplatePath(string templateName)
        {
            var outputDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var candidatePaths = new[]
            {
                Path.Combine(outputDirectory, templateName),
                Path.Combine(Directory.GetCurrentDirectory(), templateName),
                Path.Combine(outputDirectory, "..", templateName),

                // fallbacks
                Path.Combine(outputDirectory, TemplateFilename),
                Path.Combine(Directory.GetCurrentDirectory(), TemplateFilename),
                Path.Combine(outputDirectory, "..", TemplateFilename)
            };

            foreach (var path in candidatePaths)
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            throw new FileNotFoundException("Unable to locate the Scriban template file.", templateName);
        }

        private static List<NFLPlayer> GetPlayers(FanastySeason season, List<string> playerIds)
        {
            if (playerIds == null)
            {
                return new List<NFLPlayer>();
            }

            return playerIds
                .Select(id => season.GetPlayerByIndex(id))
                .OrderBy(p => GetPositionOrder(p))
                .ThenBy(p => p.Name)
                .ToList();
        }

        private static int GetPositionOrder(NFLPlayer player)
        {
            switch (player.GetPositionOrBestGuess())
            {
                case FanastyPosition.QB:
                    return 0;
                case FanastyPosition.RB:
                    return 1;
                case FanastyPosition.WR:
                    return 2;
                case FanastyPosition.K:
                    return 3;
                case FanastyPosition.DST:
                    return 4;
                default:
                    return 99;
            }
        }
    }
}
