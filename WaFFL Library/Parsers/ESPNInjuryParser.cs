using CsvHelper.Configuration.Attributes;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WaFFL.Evaluation;

namespace WaFFL.Insights
{
    public class ESPNInjuryParser
    {

        // make request to: https://www.espn.com/nfl/injuries
        // capture all text from: window['__espnfitt__'] = {
        // to: };
        // keep the { and the } in the delimiter text.
        // this should be a valid json file - load into json parser
        // iterate over '/page/content/injuries/items/'
        // for each entry, 'type/abbreviation' is the code: O=Out, Q=Questionable, IR=InjuredReserve, D=Doubtful
        // 'athlete/name' is the name.  The id can be extracted from 'athlete/href'
        // look up each person by id. If they don't exist, skip them.

        private IHttpClient httpClient;
        private FanastySeason context;

        public ESPNInjuryParser(FanastySeason season)
            : this(season, new HttpCache(new HttpClient(), TimeSpan.FromDays(1)))
        {
        }

        public ESPNInjuryParser(FanastySeason season, IHttpClient client)
        {
            this.context = season;
            this.httpClient = client;
        }

        public void Parse()
        {
            string html = this.httpClient.DownloadString("https://www.espn.com/nfl/injuries");

            string TOKEN_START = "window['__espnfitt__']={";
            string TOKEN_END = "};";
            int START_OFFSET = TOKEN_START.Length - 1;
            int END_OFFSET = TOKEN_END.Length - 1;

            int start = html.IndexOf(TOKEN_START);
            int end = html.IndexOf(TOKEN_END, start);

            string json = html.Substring(start + START_OFFSET, end - start - START_OFFSET + END_OFFSET);

            JObject payload = JObject.Parse(json);

            ClearPlayerInjuries();

            var teams = payload["page"]["content"]["injuries"];
            foreach (var team in teams)
            {
                var injuries = team["items"];
                foreach (var injury in injuries)
                {
                    var designation = injury["type"]["abbreviation"].ToString();
                    var url = injury["athlete"]["href"].ToString();
                    var desc = injury["description"].ToString();
                    var parts = url.Split(new string[] { "/" }, StringSplitOptions.None);
                    var id = parts[7];

                    var player = this.context.GetPlayer(id);
                    if (player != null)
                    {
                        player.Status = new InjuryStatus()
                        {
                            Status = GetInjuryStatus(designation),
                            Reason = desc,
                        };
                    }
                }
            }
        }

        private PlayerInjuryStatus GetInjuryStatus(string status)
        {
            switch (status)
            {
                case "Q": return PlayerInjuryStatus.Questionable;
                case "D": return PlayerInjuryStatus.Doubtful;
                case "O": return PlayerInjuryStatus.Out;
                case "IR": return PlayerInjuryStatus.InjuredReserve;
            }
            throw new InvalidOperationException("unknown injury status");
        }

        private void ClearPlayerInjuries()
        {
            foreach (var player in context.GetAllPlayers())
            {
                player.Status = null;
            }
        }

    }
}
