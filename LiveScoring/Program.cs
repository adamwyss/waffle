using Scriban;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using WaFFL.Evaluation;
using WaFFL.Evaluation.Parsers;

namespace WaFFL
{
    internal class Program
    {
        private const string TemplateFilename = "original-template.scriban";

        static void Main(string[] args)
        {
            List<string> filePaths = new List<string>();
            List<string> templates = new List<string>();
            bool processStart = false;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--output", StringComparison.OrdinalIgnoreCase))
                {
                    while (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    {
                        i += 1;
                        filePaths.Add(args[i]);
                    }
                }
                else if (args[i].Equals("--start", StringComparison.OrdinalIgnoreCase))
                {
                    processStart = true;
                }
                else if (args[i].Equals("--template", StringComparison.OrdinalIgnoreCase))
                {
                    while (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    {
                        i += 1;
                        templates.Add(args[i] + "-template.scriban");
                    }
                }
            }

            if (filePaths.Count == 0)
            {
                Console.WriteLine("Usage: WaFFLScore.exe --output <file_path> --launch <file_path>");
                return;
            }

            if (templates.Count == 0)
            {
                templates.Add(TemplateFilename);
            }

            var schedule = new WaFFL.Evaluation.Parsers.NflSchedule();
            var week = schedule.GetCurrentNflWeek();

            FanastySeason season = new FanastySeason() { Year = schedule.GetCurrentNFLSeason() };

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

            // players in the line up who have not played or who are on a bye
            // will not be in the season.  We will force all players in a lineup
            // now if they are not already entered.
            var fanasty = new ESPNFanastyParser(season.Year);
            foreach (var matchup in fanasty.GameForWeek(week))
            {
                InitializeLineup(matchup.AwayLineup, season);
                InitializeLineup(matchup.HomeLineup, season);
            }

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

            var builder = new LiveScoringModelBuilder(season, week);
            builder.AddGameSchedule(active, completed, scheduled);
            var model = builder.BuildModel(fanasty);


            for (int i = 0, j = 0; i < filePaths.Count; i++)
            {
                string filepath = filePaths[i];

                var templatePath = GetTemplatePath(templates[j]);
                var templateContent = File.ReadAllText(templatePath);
                var template = Template.Parse(templateContent);
                var rendered = template.Render(model);

                File.WriteAllText(filepath, rendered);

                if (processStart)
                    Process.Start(filepath);

                Console.WriteLine($"Rendered {templatePath} to {filepath}");

                if (templates.Count > j+1)
                {
                    j++;
                }
            }

            Console.WriteLine($"Completed!");
        }

        public static void InitializeLineup(List<string> lineup, FanastySeason season)
        {
            foreach (var playerId in lineup)
            {
                var id = playerId;

                if (id.StartsWith("-160"))
                {
                    // this is a defense, the parser will use the team code as the id for a defense.
                    // we will mirror this behavior to prevent any issues.
                    id = NFLPlayerInfoLoader.Instance.GetTeamCodeESPN(id);
                }

                var p1 = season.GetPlayer(id, p => InitializePlayer(p, season));
            }
        }

        private static void InitializePlayer(NFLPlayer player, FanastySeason season)
        {
            var id = player.Identifier;
            bool isNflTeam = id.Length == 3;

            if (isNflTeam)
            {
                var teamCode = id;
                player.Name = TeamConverter.ConvertToName(id);
                player.Position = FanastyPosition.DST;
                player.Team = season.GetTeam(id);
            }
            else
            {
                var nfl = NFLPlayerInfoLoader.Instance;

                var teamCode = nfl.GetTeamCodeESPN(id);
                player.Name = nfl.GetNameESPN(id);
                player.Position = nfl.GetPositionESPN(id);
                player.ESPNIdentifier = id;
                player.Team = season.GetTeam(teamCode);
            }
        }

        private static string GetTemplatePath(string templateName)
        {
            var outputDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var candidatePaths = new[]
            {
                Path.Combine(outputDirectory, templateName),
                Path.Combine(Directory.GetCurrentDirectory(), templateName),
                Path.Combine(outputDirectory, "..", templateName),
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
    }
}
