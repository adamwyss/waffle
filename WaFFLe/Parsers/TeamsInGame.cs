using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WaFFL.Evaluation
{
    public class TeamsInGame
    {
        NFLTeam team1;
        NFLTeam team2;

        public TeamsInGame(FanastySeason season, string code1, string code2)
            : this(season.GetTeam(code1), season.GetTeam(code2))
        {
        }

        public TeamsInGame(NFLTeam team1, NFLTeam team2)
        {
            this.team1 = team1;
            this.team2 = team2;
        }

        public NFLTeam GetOther(NFLTeam team)
        {
            if (this.team1 == team)
                return this.team2;
            if (this.team2 == team)
                return this.team1;
            throw new InvalidOperationException();
        }
    }
}
