using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;

namespace WaFFL.Evaluation
{
    public class FanastyMatchup
    {
        public FanastyMatchup()
        {
            HomeLineup = new List<string>();
            AwayLineup = new List<string>();
        }

        public string Week { get; set; }

        public FanastyTeam Home { get; set; }

        public List<string> HomeLineup { get; private set; }

        public FanastyTeam Away { get; set; }

        public List<string> AwayLineup { get; private set; }
    }

    public class FanastyTeam
    {
        public FanastyTeam(string id, string name, string code)
        {
            Id = id;
            Name = name;
            Code = code;
        }

        public string Id { get; private set; }
        
        public string Name { get; private set; }

        public string Code { get; private set; }
    }

    /// <summary />
    public class ESPNFanastyParser : IWaFFLRoster
    {
        private static readonly Dictionary<string, string> mappings = new Dictionary<string, string>()
        {
            { "Arizona Cardinals", "Cardinals D/ST" },
            { "Atlanta Falcons", "Falcons D/ST" },
            { "Baltimore Ravens", "Ravens D/ST" },
            { "Buffalo Bills", "Bills D/ST" },
            { "Carolina Panthers", "Panthers D/ST" },
            { "Cincinnati Bengals", "Bengals D/ST" },
            { "Chicago Bears", "Bears D/ST" },
            { "Cleveland Browns", "Browns D/ST" },
            { "Dallas Cowboys", "Cowboys D/ST" },
            { "Denver Broncos", "Broncos D/ST" },
            { "Detroit Lions", "Lions D/ST" },
            { "Green Bay Packers", "Packers D/ST" },
            { "Houston Texans", "Texans D/ST" },
            { "Indianapolis Colts", "Colts D/ST" },
            { "Jacksonville Jaguars", "Jaguars D/ST" },
            { "Kansas City Chiefs", "Chiefs D/ST" },
            { "Los Angeles Chargers", "Chargers D/ST" },
            { "Los Angeles Rams", "Rams D/ST" },
            { "Las Vegas Raiders", "Raiders D/ST" },
            { "Miami Dolphins", "Dolphins D/ST" },
            { "Minnesota Vikings", "Vikings D/ST" },
            { "New England Patriots", "Patriots D/ST" },
            { "New Orleans Saints", "Saints D/ST" },
            { "New York Giants", "Giants D/ST" },
            { "New York Jets", "Jets D/ST" },
            { "Philadelphia Eagles", "Eagles D/ST" },
            { "Pittsburgh Steelers", "Steelers D/ST" },
            { "Seattle Seahawks", "Seahawks D/ST" },
            { "San Francisco 49ers", "49ers D/ST" },
            { "Tampa Bay Buccaneers", "Buccaneers D/ST" },
            { "Tennessee Titans", "Titans D/ST" },
            { "Washington Commanders", "Commanders D/ST" },

        //  { "ProfootballReference Spelling", "ESPN Spelling" },
            { "D.J. Moore", "DJ Moore" },
            { "Travis Etienne", "Travis Etienne Jr." },
            { "D.K. Metcalf", "DK Metcalf" },
            { "Darrell Henderson", "Darrell Henderson Jr." },
            { "James Cook", "James Cook III" },
            { "Aaron Jones", "Aaron Jones Sr." },
            { "Brian Thomas", "Brian Thomas Jr." },
        };

        public static readonly HashSet<string> validPositions = new HashSet<string> { "0", "2", "5", "23", "16", "17" };

        /// <summary />
        private Dictionary<string, FanastyTeam> playerLookup;

        private Dictionary<string, FanastyTeam> teamLookup;

        private List<FanastyMatchup> matchups;

        private IHttpClient httpClient;

        private int year;

        private string GetWaFFLRosterUri()
        {
            return string.Format("https://lm-api-reads.fantasy.espn.com/apis/v3/games/ffl/seasons/{0}/segments/0/leagues/69765935?view=mRoster&view=mTeam&view=mMatchup&view=modular&view=mNav", year);
        }

        /// <summary />
        public ESPNFanastyParser(int year)
            : this(year, new HttpCache(new HttpClient(), TimeSpan.FromHours(1)))
        {
        }

        public ESPNFanastyParser(int year, IHttpClient httpClient)
        {
            this.playerLookup = new Dictionary<string, FanastyTeam>();
            this.teamLookup = new Dictionary<string, FanastyTeam>();
            this.httpClient = httpClient;
            this.year = year;

            this.matchups = new List<FanastyMatchup>();

            string json = this.httpClient.DownloadString(GetWaFFLRosterUri());

            JObject doc = JObject.Parse(json);
            foreach (var team in doc["teams"])
            {
                var teamCode = team["abbrev"].ToString();
                var teamName = team["name"].ToString();
                var teamId = team["id"].ToString();
                var divisionId = team["divisionId"].ToString();

                var t = new FanastyTeam(teamId, teamName, teamCode);
                teamLookup.Add(teamId, t);

                foreach (var r in team["roster"]["entries"])
                {
                    var player = r["playerPoolEntry"]["player"];
                    var name = player["fullName"].ToString();
                    var id = player["id"].ToString();

                    this.playerLookup.Add(name, t);
                    this.playerLookup.Add(id, t);
                }
            }

            foreach (var game in doc["schedule"])
            {
                try
                {

                    // lineups do not exist for matchups that have winner
                    // not all undecided matchups have a line up - the current one appears too.
                    var winner = game["winner"].ToString();
                    if (winner == "UNDECIDED")
                    {
                        var awayNode = game["away"];
                        var awayTeamId = awayNode["teamId"].ToString();
                        var homeNode = game["home"];
                        var homeTeamId = homeNode["teamId"].ToString();

                        var matchup = new FanastyMatchup()
                        {
                            Home = this.teamLookup[homeTeamId],
                            Away = this.teamLookup[awayTeamId],
                            Week = game["matchupPeriodId"].ToString()
                        };

                        ParseLineup(awayNode, matchup.AwayLineup);
                        ParseLineup(homeNode, matchup.HomeLineup);

                        if (matchup.AwayLineup.Count > 0 || matchup.HomeLineup.Count > 0)
                        {
                            this.matchups.Add(matchup);
                        }
                    }

                }
                catch(Exception ex)
                {
                    Console.WriteLine("Error when parsing fanasty matchups: ", ex.Message, game.ToString());
                    if (System.Diagnostics.Debugger.IsAttached)
                    {
                        System.Diagnostics.Debugger.Break();
                    }
                }
            }
        }

        private void ParseLineup(JToken team, List<string> lineup)
        {
            var details = team["rosterForCurrentScoringPeriod"];
            if (details != null)
            {
                foreach (var roster in details["entries"])
                {
                    var lineupSpot = roster["lineupSlotId"].ToString();
                    var playerId = roster["playerId"].ToString();

                    if (validPositions.Contains(lineupSpot))
                    {
                        lineup.Add(playerId);
                        continue;
                    }

                    if (lineupSpot == "20" || lineupSpot == "21")
                        // bench and IR
                        continue;

                    // any other position and something changed.
                    throw new InvalidOperationException("unknown lineup spot");
                }
            }
        }

        /// <summary />
        public string CheckRosterStatus(string search)
        {
            //some players are coming in with a space.  need to check enjestion.
            var trimmed = search.Trim();
            if (trimmed != search)
            {
                if (Debugger.IsAttached)
                {
                    throw new InvalidOperationException();
                }
                System.Diagnostics.Debug.WriteLine("ESPNRoster Found spaces on search term '{0}', expected: '{1}'", search, trimmed);
                search = trimmed;
            }

            string alternate;
            bool alternateExists = mappings.TryGetValue(search, out alternate);
            if (alternateExists)
            {
                search = alternate;
            }

            FanastyTeam team;
            bool found = this.playerLookup.TryGetValue(search, out team);
            if (!found)
            {
                return null;
            }

            return team.Code;
        }

        public IList<FanastyMatchup> GameForWeek(int week)
        {
            var weekString = week.ToString();
            return this.matchups.Where(m => m.Week == weekString).ToList();
        }
    }
}
