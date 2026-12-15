using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WaFFL.Evaluation;

namespace WaFFL
{
    internal sealed class LiveScoringModelBuilder
    {
        int week;
        FanastySeason season;
        HashSet<string> activeGames;
        HashSet<string> completedGames;
        Dictionary<string, DateTimeOffset> scheduledGames;

        public LiveScoringModelBuilder(FanastySeason s, int w)
        {
            this.season = s;
            this.week = w;
        }

        public void AddGameSchedule(HashSet<string> active, HashSet<string> completed, Dictionary<string, DateTimeOffset> scheduled)
        {
            this.activeGames = active;
            this.completedGames = completed;
            this.scheduledGames = scheduled;
        }

        public object BuildModel(ESPNFanastyParser fanasty)
        {
            var matches = new List<object>();

            this.season.CreateIndex();
            try
            {
                foreach (var matchup in fanasty.GameForWeek(this.week))
                {
                    var awayPlayers = GetPlayers(matchup.AwayLineup);
                    var homePlayers = GetPlayers(matchup.HomeLineup);

                    matches.Add(new
                    {
                        Away = BuildTeamModel(awayPlayers, matchup.Away.Code),
                        Home = BuildTeamModel(homePlayers, matchup.Home.Code)
                    });
                }
            }
            finally
            {
                this.season.DeleteIndex();
            }

            return new
            {
                Week = this.week,
                CurrentDateTime = DateTime.Now.ToString("MMM d, h:mmtt"),
                Matches = matches
            };
        }

        private object BuildTeamModel(IEnumerable<NFLPlayer> players, string team)
        {
            var startingLineup = players.ToList();

            var completed = startingLineup.All(p => this.completedGames.Contains(p.Team.TeamCode));

            int points = 0;
            List<object> playerModels = new List<object>();
            foreach (var player in startingLineup)
            {
                var playerModel = BuildPlayerModel(player, out int playersPoints);
                playerModels.Add(playerModel);

                points += playersPoints;
            }

            return new
            {
                Code = team,
                Score = points,
                Completed = completed,
                Players = playerModels
            };
        }

        private List<NFLPlayer> GetBackupsForStarter(NFLPlayer player)
        {
            var position = player.Position;
            if (position != FanastyPosition.QB && position != FanastyPosition.K)
            {
                // only quarterback and kickers are allowed to use backups.
                return new List<NFLPlayer>();
            }

            var gamelog = player.GameLog.SingleOrDefault(p => p.Week == this.week);
            if (gamelog == null)
            {
                // the player must have played to get a backup. although not
                // perfect, this is the best check we can make. if a player
                // gets injured before they complete a stat that we track, then
                // we won't know they played.
                return new List<NFLPlayer>();
            }

            var teamCode = player.Team.TeamCode;

            var backups = this.season.GetAllPlayers()
                .Where(p => p.Position == position)
                .Where(p => p.Team.TeamCode == teamCode)
                .Where(p => p.Identifier != player.Identifier)
                .Where(p => p.GameLog.Any(g => g.Week == this.week));

            return backups.ToList();
        }

        private string GetGameTime(NFLPlayer player)
        {
            var teamCode = player.Team.TeamCode;
            bool exists = this.scheduledGames.TryGetValue(teamCode, out DateTimeOffset gameTime);
            if (exists)
            {
                TimeZoneInfo pacificZone = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
                DateTimeOffset gameTimeWestCoast = TimeZoneInfo.ConvertTime(gameTime, pacificZone);

                string gameTimeStr = gameTimeWestCoast.ToString("ddd h:mm tt", CultureInfo.InvariantCulture);
                return gameTimeStr;
            }

            return string.Empty;
        }

        private object BuildPlayerModel(NFLPlayer player, out int pointsScored)
        {
            var pos = player.GetPositionOrBestGuess().ToString();
            var name = player.Name;
            var shortname = GenerateShortenName(player);

            bool inActiveGame = this.activeGames.Contains(player.Team.TeamCode);

            var game = player.GameLog.SingleOrDefault(g => g.Week == this.week);
            if (game != null)
            {
                var points = game.GetFanastyPoints();
                var details = game.GetFanastyPointsDetails();

                List<NFLPlayer> backups = GetBackupsForStarter(player);
                foreach (var backup in backups)
                {
                    var backupGame = backup.GameLog.Single(g => g.Week == this.week);
                    var backupPoints = backupGame.GetFanastyPoints();
                    if (backupPoints != 0)
                    {
                        var attrib = string.Format(" +{0}({1})", GenerateShortenName(backup), backupGame.GetFanastyPointsDetails());
                        details = details + attrib;
                    }

                    // add the backup points to the players points
                    points += backupPoints;
                }

                if (details == "DNP" && inActiveGame)
                {
                    details = "...";
                }

                pointsScored = points;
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

            pointsScored = 0;
            return new
            {
                Position = pos,
                Name = name,
                ShortName = shortname,
                Points = "--",
                Detail = inActiveGame ? "..." : GetGameTime(player),
                Highlighted = inActiveGame,
                HasPoints = false
            };
        }

        private string GenerateShortenName(NFLPlayer player)
        {
            var name = player.Name;

            if (player.Position == FanastyPosition.DST)
            {
                return name.Split(' ').Last();
            }

            return FanastySeason.FormatPlayerNameWithFirstInitial(name);
        }

        private List<NFLPlayer> GetPlayers(List<string> playerIds)
        {
            if (playerIds == null)
            {
                return new List<NFLPlayer>();
            }

            if (playerIds.Count != 7)
            {
                System.Diagnostics.Debugger.Break();
            }

            var lineup = playerIds
                .Select(id => this.season.GetPlayerByIndex(id))
                .OrderBy(p => GetPositionOrder(p))
                .ToList();

            while (lineup.Count < 7)
            {
                var p = new NFLPlayer("fake");
                p.Name = "Foo Foo";
                p.Team = this.season.GetTeam("NYJ");
                p.Position = FanastyPosition.DST;
                lineup.Add(p);
            }

            return lineup;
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
