
namespace WaFFL.Evaluation
{
    public interface IWaFFLRoster
    {
        string CheckRosterStatus(string search);
    }

    /// <summary />
    public static class WaFFLTeam
    {
        /// <summary />
        private static IWaFFLRoster provider;

        public static string IsRosteredOn(NFLPlayer player, int year)
        {
            string search = player.ESPNIdentifier;
            if (search == null)
            {
                search = player.Name;
            }

            return IsRosteredOn(search, year);
        }

        /// <summary />
        public static string IsRosteredOn(string search, int year)
        {
            if (provider == null)
            {
                provider = new ESPNFanastyParser(year);
            }

            return provider.CheckRosterStatus(search);
        }
    }
}
