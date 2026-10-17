using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace WaFFL.Evaluation
{
    /// <summary />
    public static class PlayerExtensions
    {
        public static bool IsRelevant(this NFLPlayer player)
        {
            if (Global.ACTIVE_TEAM_SET && WaFFLTeam.IsRosteredOn(player, Global.YEAR) == Global.ACTIVE_TEAM)
            {
                return true;
            }

            int games = player.GameLog.Count(g => !g.IsDNP());
            if (games == 0)
                return false;

            return true;
        }
    }
}
