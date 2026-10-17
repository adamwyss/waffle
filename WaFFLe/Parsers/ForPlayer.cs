using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WaFFL.Evaluation
{
    public class For
    {
        public static For Player(NFLPlayer player)
        {
            return new For(player);
        }

        NFLPlayer _player;

        private For(NFLPlayer player)
        {
            _player = player;
        }

        public For CheckName(string name)
        {
            if (_player.Name != name)
            {
                Console.WriteLine("NAME-CHANGE: Updating players name from '{0}' to '{1}'.", _player.Name, name);
                _player.Name = name;
            }
            return this;
        }

        public For CheckPosition(FanastyPosition position)
        {
            if (_player.Position != position)
            {
                // do not log if the position was undefined.
                if (_player.Position != FanastyPosition.UNKNOWN)
                {
                    Console.WriteLine("POSITION-CHANGE: '{0}' position is now '{1}'.  previously: '{2}'", _player.Name, position, _player.Position);
                }
                _player.Position = position;
            }
            return this;
        }

        public For CheckTeam(NFLTeam team)
        {
            if (_player.Team != team)
            {
                // do not log if the team was undefined.
                if (_player.Team != null)
                {
                    Console.WriteLine("TEAM-CHANGE: '{0}' is now on team '{1}'.  previously: '{2}'", _player.Name, team.TeamCode, _player.Team.TeamCode);
                }

                _player.Team = team;
            }
            return this;
        }

        public void UpdateIfChanged()
        {
        }
    }
}
