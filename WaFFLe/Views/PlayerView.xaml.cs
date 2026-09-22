using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WaFFL.Evaluation.Views.ViewModels;

namespace WaFFL.Evaluation
{
    /// <summary>
    /// Interaction logic for PlayerView.xaml
    /// </summary>
    public partial class PlayerView : UserControl, ISelectable
    {
        /// <summary />
        public static readonly DependencyProperty FilterProperty = DependencyProperty.Register(
            "Filter",
            typeof(string),
            typeof(PlayerView),
            new PropertyMetadata(null, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeQBProperty = DependencyProperty.Register(
            "IsScopeQB",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(true, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeRBProperty = DependencyProperty.Register(
            "IsScopeRB",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(true, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeWRProperty = DependencyProperty.Register(
            "IsScopeWR",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(true, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeKProperty = DependencyProperty.Register(
            "IsScopeK",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(true, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeDSTProperty = DependencyProperty.Register(
            "IsScopeDST",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(true, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeAvailableProperty = DependencyProperty.Register(
            "IsScopeAvailable",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(false, WhenFilterPropertyChanged));

        public static readonly DependencyProperty IsScopeHighlightedProperty = DependencyProperty.Register(
            "IsScopeHighlighted",
            typeof(bool),
            typeof(PlayerView),
            new PropertyMetadata(false, WhenFilterPropertyChanged));

        private static void WhenFilterPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            PlayerView view = (PlayerView)sender;
            view.ScheduleFilter();
        }

        bool registered = false;

        List<PlayerViewModel> allPlayers;
        private readonly DispatcherTimer filterTimer;

        public PlayerView()
        {
            this.Players = new ObservableCollection<PlayerViewModel>();
            this.filterTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            this.filterTimer.Tick += this.WhenFilterTimerTick;

            this.InitializeComponent();
            this.DataContext = this;

            this.Loaded += delegate
                {
                    if (!this.registered)
                    {
                        for (DependencyObject obj = this; obj != null; obj = LogicalTreeHelper.GetParent(obj))
                        {
                            MainWindow window = obj as MainWindow;
                            if (window != null)
                            {
                                window.RegisterForSeasonChanges(
                                    delegate(FanastySeason season)
                                    {
                                        var players = new PlayerLoader(season);

                                        this.Dispatcher.BeginInvoke(
                                            new Action<IEnumerable<PlayerViewModel>>(this.Refresh),
                                            players.GetViewModels());
                                    });
                                this.registered = true;
                                break;
                            }
                        }
                    }
                };
        }

        public ObservableCollection<PlayerViewModel> Players { get; private set; }

        /// <summary />
        public string Filter
        {
            get { return (string)this.GetValue(FilterProperty); }
            set { this.SetValue(FilterProperty, value); }
        }

        /// <summary />
        public bool IsScopeQB
        {
            get { return (bool)this.GetValue(IsScopeQBProperty); }
            set { this.SetValue(IsScopeQBProperty, value); }
        }

        /// <summary />
        public bool IsScopeRB
        {
            get { return (bool)this.GetValue(IsScopeRBProperty); }
            set { this.SetValue(IsScopeRBProperty, value); }
        }

        /// <summary />
        public bool IsScopeWR
        {
            get { return (bool)this.GetValue(IsScopeWRProperty); }
            set { this.SetValue(IsScopeWRProperty, value); }
        }

        /// <summary />
        public bool IsScopeK
        {
            get { return (bool)this.GetValue(IsScopeKProperty); }
            set { this.SetValue(IsScopeKProperty, value); }
        }

        /// <summary />
        public bool IsScopeDST
        {
            get { return (bool)this.GetValue(IsScopeDSTProperty); }
            set { this.SetValue(IsScopeDSTProperty, value); }
        }

        /// <summary />
        public bool IsScopeAvailable
        {
            get { return (bool)this.GetValue(IsScopeAvailableProperty); }
            set { this.SetValue(IsScopeAvailableProperty, value); }
        }

        /// <summary />
        public bool IsScopeHighlighted
        {
            get { return (bool)this.GetValue(IsScopeHighlightedProperty); }
            set { this.SetValue(IsScopeHighlightedProperty, value); }
        }
        
        public PlayerViewModel SelectedItem
        {
            get { return this.dg.SelectedItem as PlayerViewModel; }
        }

        private void Refresh(IEnumerable<PlayerViewModel> players)
        {
            this.allPlayers = new List<PlayerViewModel>(players);
            this.ApplyFilter();
        }

        private void ScheduleFilter()
        {
            this.filterTimer.Stop();

            if (this.Players.Count < 20)
            {
                this.ApplyFilter();
                return;
            }

            this.filterTimer.Start();
        }

        private void WhenFilterTimerTick(object sender, EventArgs e)
        {
            this.filterTimer.Stop();
            this.ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (this.allPlayers == null)
            {
                return;
            }

            IEnumerable<PlayerViewModel> filteredList = this.allPlayers.Where(IsNotFiltered);

            var remove = this.Players.Except(filteredList).ToArray();
            var add = filteredList.Except(this.Players).ToArray();

            foreach (PlayerViewModel player in remove)
            {
                this.Players.Remove(player);
            }

            foreach (PlayerViewModel player in add)
            {
                this.Players.Add(player);
            }
        }

        private bool IsNotFiltered(PlayerViewModel player)
        {
            switch (player.PlayerData.GetPositionOrBestGuess())
            {
                case FanastyPosition.QB:
                    if (!this.IsScopeQB) return false;
                    break;
                case FanastyPosition.RB:
                    if (!this.IsScopeRB) return false;
                    break;
                case FanastyPosition.WR:
                    if (!this.IsScopeWR) return false;
                    break;
                case FanastyPosition.K:
                    if (!this.IsScopeK) return false;
                    break;
                case FanastyPosition.DST:
                    if (!this.IsScopeDST) return false;
                    break;
            }

            bool a = true;
            bool h = true;
            if (this.IsScopeAvailable && player.IsAvailable)
                a = false;
            if (this.IsScopeHighlighted && !player.IsHighlighted)
                h = false;

            if (!a && !this.IsScopeHighlighted)
                return false;
            else if (!h && !this.IsScopeAvailable)
                return false;
            else if (!a && !h)
                return false;

            if (this.Filter == null)
            {
                return true;
            }

            if (Filter.StartsWith("team:", StringComparison.OrdinalIgnoreCase))
            {
                string teamFilter = Filter.Substring("team:".Length).Trim();
                return string.Equals(player.RosteredWaFFLTeam, teamFilter, StringComparison.OrdinalIgnoreCase);
            }

            return player.Name.IndexOf(Filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void WhenCopySpellingCorrectionClicked(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = sender as MenuItem;
            if (menuItem != null)
            {
                PlayerViewModel viewModel = menuItem.DataContext as PlayerViewModel;
                if (viewModel != null)
                {
                    string clipboardText = string.Format("{{ \"{0}\", \"\" }},", viewModel.Name);
                    Clipboard.SetText(clipboardText);
                }
            }
        }

        private void WhenShowScoreDetailsClicked(object sender, RoutedEventArgs e)
        {
            var players = new List<NFLPlayer>();

            if (this.dg != null && this.dg.SelectedItems != null && this.dg.SelectedItems.Count > 0)
            {
                foreach (var selectedItem in this.dg.SelectedItems)
                {
                    var viewModel = selectedItem as PlayerViewModel;
                    if (viewModel != null && viewModel.PlayerData != null)
                    {
                        players.Add(viewModel.PlayerData);
                    }
                }
            }

            if (players.Count == 0)
            {
                MenuItem menuItem = sender as MenuItem;
                if (menuItem != null)
                {
                    PlayerViewModel viewModel = menuItem.DataContext as PlayerViewModel;
                    if (viewModel != null && viewModel.PlayerData != null)
                    {
                        players.Add(viewModel.PlayerData);
                    }
                }
            }

            if (players.Count > 0)
            {
                ScoreDetailsWindow window = new ScoreDetailsWindow(players.Distinct());
                window.Owner = Window.GetWindow(this);
                window.ShowDialog();
            }
        }

        private void WhenSetPositionClicked(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = sender as MenuItem;
            if (menuItem != null)
            {
                PlayerViewModel viewModel = menuItem.DataContext as PlayerViewModel;
                if (viewModel != null)
                {
                    switch (menuItem.Header)
                    {
                        case "QB":
                            viewModel.PlayerData.Position = FanastyPosition.QB;
                            viewModel.InvalidatePosition();
                            break;
                        case "RB":
                            viewModel.PlayerData.Position = FanastyPosition.RB;
                            viewModel.InvalidatePosition();
                            break;
                        case "WR":
                            viewModel.PlayerData.Position = FanastyPosition.WR;
                            viewModel.InvalidatePosition();
                            break;
                        case "K":
                            viewModel.PlayerData.Position = FanastyPosition.K;
                            viewModel.InvalidatePosition();
                            break;
                        case "DST":
                            viewModel.PlayerData.Position = FanastyPosition.DST;
                            viewModel.InvalidatePosition();
                            break;
                    }
                    

                }
            }
        }
    }
}
