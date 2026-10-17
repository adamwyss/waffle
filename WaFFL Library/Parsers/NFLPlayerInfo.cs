using CsvHelper;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace WaFFL.Evaluation.Parsers
{
    public sealed class PlayerInfo
    {
        public string gsis_id { get; set; }
        public string display_name { get; set; }
        public string common_first_name { get; set; }
        public string first_name { get; set; }
        public string last_name { get; set; }
        public string short_name { get; set; }
        public string football_name { get; set; }
        public string suffix { get; set; }
        public string esb_id { get; set; }
        public string nfl_id { get; set; }
        public string pfr_id { get; set; }
        public string pff_id { get; set; }
        public string otc_id { get; set; }
        public string espn_id { get; set; }
        public string smart_id { get; set; }
        public string birth_date { get; set; }
        public string position_group { get; set; }
        public string position { get; set; }
        public string ngs_position_group { get; set; }
        public string ngs_position { get; set; }
        public string height { get; set; }
        public string weight { get; set; }
        public string headshot { get; set; }
        public string college_name { get; set; }
        public string college_conference { get; set; }
        public string jersey_number { get; set; }
        public string rookie_season { get; set; }
        public string last_season { get; set; }
        public string latest_team { get; set; }
        public string status { get; set; }
        public string ngs_status { get; set; }
        public string ngs_status_short_description { get; set; }
        public string years_of_experience { get; set; }
        public string pff_position { get; set; }
        public string pff_status { get; set; }
        public string draft_year { get; set; }
        public string draft_round { get; set; }
        public string draft_pick { get; set; }
        public string draft_team { get; set; }
    }


    public class NFLPlayerInfoLoader
    {
        public static readonly NFLPlayerInfoLoader Instance = new NFLPlayerInfoLoader(new HttpCache(new HttpClient(), TimeSpan.FromDays(7)));

        public List<PlayerInfo> players;
        private readonly IHttpClient httpClient;

        public NFLPlayerInfoLoader(IHttpClient httpClient)
        {
            this.httpClient = httpClient;
            string json = this.httpClient.DownloadString("https://github.com/nflverse/nflverse-data/releases/download/players/players.csv");

            using (var reader = new StringReader(json))
            using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
            {
                this.players = csv.GetRecords<PlayerInfo>().ToList();
            }
        }

        public FanastyPosition GetPosition(string identifier)
        {
            var player = this.players.SingleOrDefault(p => p.pfr_id == identifier);
            if (player != null)
            {
                string code = player.position;
                switch (code)
                {
                    case "QB":
                        return FanastyPosition.QB;
                    case "RB":
                    case "FB":
                        return FanastyPosition.RB;
                    case "WR":
                    case "TE":
                        return FanastyPosition.WR;
                    case "K":
                        return FanastyPosition.K;
                }
            }

            return FanastyPosition.UNKNOWN;
        }

        public string GetNameESPN(string identifier)
        {
            var player = this.players.SingleOrDefault(p => p.espn_id == identifier);
            return player.display_name;
        }

        public string GetTeamCodeESPN(string identifier)
        {
            if (identifier.StartsWith("-160"))
            {
                // we have a team, lets go find it
                return CodeToId.Single(kvp => kvp.Value == identifier).Key;
            }

            var player = this.players.SingleOrDefault(p => p.espn_id == identifier);

            bool exists = _teamCodeLookup.TryGetValue(player.latest_team, out string code);
            if (exists)
            {
                return code;
            }

            throw new InvalidOperationException("unknown code");
        }

        // they look 90% the same.  should we only store and translate the deltas?
        private Dictionary<string, string> _teamCodeLookup = new Dictionary<string, string>()
        {
            { "ARI", "ARI" },
            { "ATL", "ATL" },
            { "BAL", "BAL" },
            { "BUF", "BUF" },
            { "CAR", "CAR" },
            { "CHI", "CHI" },
            { "CIN", "CIN" },
            { "CLE", "CLE" },
            { "DAL", "DAL" },
            { "DEN", "DEN" },
            { "DET", "DET" },
            { "GB", "GNB" },
            { "HOU", "HOU" },
            { "IND", "IND" },
            { "JAX", "JAX" },
            { "KC", "KAN" },
            { "LV", "LVR" },
            { "LAC", "LAC" },
            { "LA", "LAR" },
            { "MIA", "MIA" },
            { "MIN", "MIN" },
            { "NE", "NWE" },
            { "NO", "NOR" },
            { "NYG", "NYG" },
            { "NYJ", "NYJ" },
            { "PHI", "PHI" },
            { "PIT", "PIT" },
            { "SF", "SFO" },
            { "SEA", "SEA" },
            { "TB", "TAM" },
            { "TEN", "TEN" },
            { "WAS", "WAS" },
        };

        public FanastyPosition GetPositionESPN(string identifier)
        {
            var player = this.players.SingleOrDefault(p => p.espn_id == identifier);
            if (player != null)
            {
                string code = player.position;
                switch (code)
                {
                    case "QB":
                        return FanastyPosition.QB;
                    case "RB":
                    case "FB":
                        return FanastyPosition.RB;
                    case "WR":
                    case "TE":
                        return FanastyPosition.WR;
                    case "K":
                        return FanastyPosition.K;
                }
            }

            return FanastyPosition.UNKNOWN;
        }

        public string GetEspnId(string identifier)
        {
            if (identifier.Length == 3 && CodeToId.TryGetValue(identifier, out string espnId))
            {
                return espnId;
            }

            var player = this.players.SingleOrDefault(p => p.pfr_id == identifier);
            if (player != null)
                return player.espn_id;
            return null;
        }

        public static readonly Dictionary<string, string> CodeToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ARI", "-16022" },
            { "ATL", "-16001" },
            { "BAL", "-16033" },
            { "BUF", "-16002" },
            { "CAR", "-16029" },
            { "CHI", "-16003" },
            { "CIN", "-16004" },
            { "CLE", "-16005" },
            { "DAL", "-16006" },
            { "DEN", "-16007" },
            { "DET", "-16008" },
            { "GNB", "-16009" },
            { "HOU", "-16034" },
            { "IND", "-16011" },
            { "JAX", "-16030" },
            { "KAN", "-16012" },
            { "LAC", "-16024" },
            { "LAR", "-16014" },
            { "LVR", "-16013" },
            { "MIA", "-16015" },
            { "MIN", "-16016" },
            { "NWE", "-16017" },
            { "NOR", "-16018" },
            { "NYG", "-16019" },
            { "NYJ", "-16020" },
            { "PHI", "-16021" },
            { "PIT", "-16023" },
            { "SEA", "-16026" },
            { "SFO", "-16025" },
            { "TAM", "-16027" },
            { "TEN", "-16010" },
            { "WAS", "-16028" },
        };
    }
}
