using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WaFFL.Evaluation;
using WaFFL.Evaluation.Parsers;

namespace WaFFL
{
    internal class Program
    {
        static void Main(string[] args)
        {
            string filePath = null;

            // Loop through the arguments to find the "--output" flag
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--output", StringComparison.OrdinalIgnoreCase))
                {
                    // Ensure there is another argument after the flag representing the path
                    if (i + 1 < args.Length)
                    {
                        filePath = args[i + 1];
                    }
                    break;
                }
            }

            // If the flag wasn't found or the path is missing, show instructions and exit
            if (string.IsNullOrWhiteSpace(filePath))
            {
                Console.WriteLine("Error: Missing required output file path.");
                Console.WriteLine("Usage: WaFFLScore.exe --output <file_path>");
                return;
            }

            // Format the current date and time without military time
            string currentDateTime = DateTime.Now.ToString("MMM d, h:mmtt");

            // Overwrite the file contents with the current timestamp (creates the file if it doesn't exist)
            WaFFL.Evaluation.Parsers.NflSchedule s = new WaFFL.Evaluation.Parsers.NflSchedule();
            var week = s.GetCurrentNflWeek();

            FanastySeason season = new FanastySeason() { Year = Global.YEAR };
            WaFFLPersister.TryLoadSeason(@"C:\Users\adwyss\OneDrive - Microsoft\Documents\WaFFL\waffl-ESPN.fanastyseason2026", out season, out var ignore);

            var overrides = new List<Override> {
                new Override("/events", TimeSpan.FromDays(1)),
            };
            var client = new DynamicTTLHttpCache(new HttpDelay(new HttpClient(), 200, 400), TimeSpan.FromMinutes(25), overrides);
            var parser = new WaFFL.Evaluation.Parsers.ESPNParser(season, false, null, client);
            parser.ParseWeek(week);

            var active = parser.ActiveGames;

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

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<html>");
            sb.AppendLine("<head>");
            AppendGoogleAnalytics(sb);
            sb.AppendFormat("<title>WaFFL Week {0}</title>", week);
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendFormat("<b>WaFFL Week {0}</b> <br/>", week);
            sb.AppendFormat("Last Updated: {0} <br/>", currentDateTime);
            sb.AppendLine("<br/>");

            var fanasty = new ESPNFanastyParser();
            sb.AppendFormat("<table>");
            season.CreateIndex();
            foreach (var matchup in fanasty.GameForWeek(week))
            {
                    
                sb.AppendLine("<tr>");
                sb.AppendLine("<td>");
                TeamScore(sb, GetPlayers(season, matchup.AwayLineup), matchup.Away.Code, week, active);
                sb.AppendLine("</td>");
                sb.AppendLine("<td style='width:10px'></td>");
                sb.AppendLine("<td>");
                TeamScore(sb, GetPlayers(season, matchup.HomeLineup), matchup.Home.Code, week, active);
                sb.AppendLine("</td>");
                sb.AppendLine("</tr>");

            }
            season.DeleteIndex();
            sb.AppendLine("</table>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            if (filePath == "CONSOLE")
            {
                Console.WriteLine(sb.ToString());
            }
            else
            {
                File.WriteAllText(filePath, sb.ToString());
            }
            
            Console.WriteLine($"Successfully wrote to: {filePath}");
        }

        private static List<NFLPlayer> GetPlayers(FanastySeason season, List<string> playerIds)
        {
            return playerIds.Select(id => season.GetPlayerByIndex(id)).OrderBy(p => GetPositionOrder(p)).ThenBy(p => p.Name).ToList();
        }

        private static int GetPositionOrder(NFLPlayer player)
        {
            if (player == null)
            {
                return 99;
            }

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

        public static void AppendGoogleAnalytics(StringBuilder sb)
        {
            sb.AppendLine("<!-- Google tag (gtag.js) -->");
            sb.AppendLine("<script async src='https://www.googletagmanager.com/gtag/js?id=G-9V67JKJE47'></script>");
            sb.AppendLine("<script>");
            sb.AppendLine("  window.dataLayer = window.dataLayer || [];");
            sb.AppendLine("  function gtag(){dataLayer.push(arguments);}");
            sb.AppendLine("  gtag('js', new Date());");
            sb.AppendLine("  gtag('config', 'G-9V67JKJE47');");
            sb.AppendLine("</script>");
        }

        private static void TeamScore(StringBuilder sb, IEnumerable<NFLPlayer> players, string team, int week, HashSet<string> activeGames)
        {
            sb.AppendLine("<table>");

            sb.AppendLine("<tr>");
            sb.AppendFormat("<td style='font-size:larger;font-weight:bold;text-align:center;'>{0}</td>", team);
            sb.AppendLine("<td></td>");

            var x = players.SelectMany(p => p.GameLog).Where(g => g.Week == week);
            var points = x.Sum(g => g.GetFanastyPoints());
            var completed = x.Count() == players.Count();

            sb.AppendFormat("<td style='font-size:larger;text-align:center;'>{0}{1}</td>", points, completed?"":"+");
            sb.AppendLine("</tr>");

            foreach (var player in players)
            {
                bool active = activeGames.Contains(player.Team.TeamCode);

                RecordPlayerScore(sb, player, week, active);
            }

            sb.AppendLine("</table>");
        }

        private static void RecordPlayerScore(StringBuilder sb, NFLPlayer player, int week, bool inActiveGame)
        {
            string style = " style='background-color: #EAB308 !important;color: #ffffff !important;'";
            sb.AppendLine("<tr>");

            if (player == null)
            {
                sb.Append("<td colspan='3'>Player not found!</td>");
            }

            var pos = player.GetPositionOrBestGuess().ToString();
            var name = player.Name;
            var display = string.Join(":", pos, name);

            var game = player.GameLog.SingleOrDefault(g => g.Week == week);
            if (game != null)
            {
                var points = game.GetFanastyPoints();
                var details = game.GetFanastyPointsDetails();

                sb.AppendFormat("<td{3}>{0}</td><td>{1}</td><td style='color:gray'>{2}</td>", display, points, details, inActiveGame ? style : string.Empty);
            }
            else
            {
                sb.AppendFormat("<td>{0}</td><td>{1}</td><td style='color:lightgray'>{2}</td>", display, "--", "...");
            }

            sb.AppendLine("</tr>");
        }
    }
}
