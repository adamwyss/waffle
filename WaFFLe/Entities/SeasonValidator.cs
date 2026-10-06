using System;
using System.Collections.Generic;

namespace WaFFL.Evaluation.Entities
{
    public class SeasonValidator
    {
        private readonly FanastySeason _season;
        int unknownPositions = 0;

        public SeasonValidator(FanastySeason season)
        {
            _season = season;
        }

        public void Validate()
        {
            this.unknownPositions = 0;

            var players = _season.GetAllPlayers();
            foreach (var player in players)
            {
                AssertPositionKnown(player, player.Position, "Unknown player position");

                AssertNotNull(player, player.Name, "player name", "Missing player name");
                AssertNotNull(player, player.Identifier, "player identifier", "Missing player identifier");
                AssertNotNull(player, player.ESPNIdentifier, "espn identifier", "Missing espn identifier");
                AssertNotNull(player, player.Team, "team", "Missing team");

                var seenWeeks = new HashSet<int>();
                foreach (var game in player.GameLog)
                {
                    AssertNotNull(player, game.Opponent, "opponent", "Missing opponent");

                    if (!seenWeeks.Add(game.Week))
                    {
                        Console.WriteLine(string.Format("VALIDATION-ERROR::{0} ({1}): Duplicate week entry", player.Name ?? player.Identifier ?? "unknown", game.Week));
                    }

                    var p = game.Passing;
                    if (p != null)
                    {
                        AssertEqual(player, game, p.TD, p.TD_YDS, "Passing Touchdowns");
                    }

                    var r = game.Rushing;
                    if (r != null)
                    {
                        AssertEqual(player, game, r.TD, r.TD_YDS, "Rushing Touchdowns");
                    }

                    var c = game.Receiving;
                    if (c != null)
                    {
                        AssertEqual(player, game, c.TD, c.TD_YDS, "Receiving Touchdowns");
                    }

                    var k = game.Kicking;
                    if (k != null)
                    {
                        AssertEqual(player, game, k.FGM, k.FG_YDS, "Field Goals Made");
                        AssertEqual(player, game, k.FGA - k.FGM, k.FG_MISS_YDS, "Field Goals Missed");
                    }
                }
            }

            AssertPositionKnown(this.unknownPositions);
        }

        private void AssertPositionKnown(NFLPlayer player, FanastyPosition position, string errorMessage)
        {
            if (position == FanastyPosition.UNKNOWN)
            {
                // Console.WriteLine(string.Format("VALIDATION-WARNING::{0}: {1}", player.Name ?? player.Identifier ?? "unknown", errorMessage));
                this.unknownPositions++;
            }
        }

        private void AssertPositionKnown(int unknownPositions)
        {
            if (unknownPositions > 0)
            {
                Console.WriteLine(string.Format("VALIDATION-WARNING:: {0} plays with unknown positions", unknownPositions));
            }
        }

        private void AssertNotNull(NFLPlayer player, object value, string valueName, string errorMessage)
        {
            if (value == null)
            {
                Console.WriteLine(string.Format("VALIDATION-ERROR::{0}: {1}", player.Name ?? player.Identifier ?? "unknown", errorMessage));
            }
        }

        private void AssertStringExists(NFLPlayer player, string value, string valueName, string errorMessage)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Console.WriteLine(string.Format("VALIDATION-ERROR::{0}: {1}", player.Name ?? player.Identifier ?? "unknown", errorMessage));
            }
        }

        private void AssertEqual(NFLPlayer player, Game game, int expected, List<int> actual, string errorMessage)
        {
            if (actual == null)
            {
                if (expected == 0)
                {
                    return;
                }

                Console.WriteLine(string.Format("VALIDATION-ERROR::{0} ({1}): {2} Expected {3} but got null", player.Name, game.Week, errorMessage, expected));
                return;
            }

            if (actual.Count != expected)
            {
                Console.WriteLine(string.Format("VALIDATION-ERROR::{0} ({1}): {2} Expected {3} but got {4}", player.Name, game.Week, errorMessage, expected, actual.Count));
            }
        }
    }
}
