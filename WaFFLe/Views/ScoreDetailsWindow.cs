using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace WaFFL.Evaluation
{
    public class ScoreDetailsWindow : Window
    {
        private readonly List<NFLPlayer> players;
        private readonly DataGrid detailsGrid;
        private ComboBox weekSelector;
        private TextBlock totalScoreText;
        private Button copyScoreButton;
        private bool isUpdatingWeekSelector;

        public ScoreDetailsWindow(NFLPlayer player)
            : this(player != null ? new[] { player } : Enumerable.Empty<NFLPlayer>())
        {
        }

        public ScoreDetailsWindow(IEnumerable<NFLPlayer> players)
        {
            this.players = players == null
                ? new List<NFLPlayer>()
                : players.Where(p => p != null).Distinct().ToList();

            var playerName = this.players.Count == 1 ? this.players[0].Name : "Selected players";
            if (this.players.Count > 1)
            {
                this.Title = "Boxscore";
            }
            else
            {
                this.Title = string.Format("{0} - Score Details", playerName);
            }
            this.Width = 760;
            this.Height = 420;
            this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            this.ResizeMode = ResizeMode.NoResize;
            this.ShowInTaskbar = true;

            var root = new Grid();
            root.Margin = new Thickness(12);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            if (this.players.Count > 1)
            {
                var topPanel = new DockPanel
                {
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var summaryPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Left
                };

                this.totalScoreText = new TextBlock
                {
                    FontWeight = FontWeights.Bold,
                    FontSize = 20,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                summaryPanel.Children.Add(this.totalScoreText);

                this.copyScoreButton = new Button
                {
                    Content = "Copy boxscore",
                    Padding = new Thickness(12, 4, 12, 4)
                };
                this.copyScoreButton.Click += this.WhenCopyScoreClicked;
                summaryPanel.Children.Add(this.copyScoreButton);

                DockPanel.SetDock(summaryPanel, Dock.Left);
                topPanel.Children.Add(summaryPanel);

                this.weekSelector = new ComboBox
                {
                    MinWidth = 120,
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                this.weekSelector.SelectionChanged += this.WhenWeekSelected;
                DockPanel.SetDock(this.weekSelector, Dock.Right);
                topPanel.Children.Add(this.weekSelector);

                Grid.SetRow(topPanel, 0);
                root.Children.Add(topPanel);
            }

            this.detailsGrid = new DataGrid();
            this.detailsGrid.AutoGenerateColumns = false;
            this.detailsGrid.IsReadOnly = true;
            this.detailsGrid.CanUserAddRows = false;
            this.detailsGrid.CanUserDeleteRows = false;
            this.detailsGrid.CanUserResizeRows = false;
            this.detailsGrid.SelectionMode = DataGridSelectionMode.Single;
            this.detailsGrid.SelectionUnit = DataGridSelectionUnit.FullRow;
            this.detailsGrid.RowHeaderWidth = 0;
            this.detailsGrid.HeadersVisibility = DataGridHeadersVisibility.Column;
            this.detailsGrid.GridLinesVisibility = DataGridGridLinesVisibility.None;
            this.detailsGrid.Margin = new Thickness(0);
            this.detailsGrid.BorderThickness = new Thickness(1);

            if (this.players.Count > 1)
            {
                this.detailsGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = "Pos",
                    Binding = new Binding("Position"),
                    Width = 50,
                    IsReadOnly = true
                });

                this.detailsGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = "Player",
                    Binding = new Binding("Player"),
                    Width = 140,
                    IsReadOnly = true
                });
            }
            else
            {
                this.detailsGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = "Week",
                    Binding = new Binding("Week"),
                    Width = 60,
                    IsReadOnly = true
                });
            }

            this.detailsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "Points",
                Binding = new Binding("Points"),
                Width = 90,
                IsReadOnly = true
            });

            this.detailsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "Details",
                Binding = new Binding("Details"),
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                IsReadOnly = true
            });

            var copyColumn = new DataGridTemplateColumn
            {
                Header = "Action",
                Width = 70,
                IsReadOnly = true
            };

            var copyCellTemplate = new DataTemplate();
            var copyButtonFactory = new FrameworkElementFactory(typeof(Button));
            copyButtonFactory.SetValue(Button.ContentProperty, "Copy");
            copyButtonFactory.SetValue(Button.MarginProperty, new Thickness(2, 1, 2, 1));
            copyButtonFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, args) =>
            {
                var button = sender as Button;
                if (button == null)
                {
                    return;
                }

                var row = button.DataContext as ScoreDetailsRow;
                if (row != null)
                {
                    Clipboard.SetText(row.Details);
                }
            }));
            copyCellTemplate.VisualTree = copyButtonFactory;
            copyColumn.CellTemplate = copyCellTemplate;
            this.detailsGrid.Columns.Add(copyColumn);

            Grid.SetRow(this.detailsGrid, 1);
            root.Children.Add(this.detailsGrid);

            var footer = new DockPanel
            {
                Margin = new Thickness(0, 12, 0, 0)
            };


            var closeButton = new Button
            {
                Content = "Close",
                Width = 90,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 0, 0)
            };
            closeButton.Click += (sender, args) => this.Close();
            DockPanel.SetDock(closeButton, Dock.Right);
            footer.Children.Add(closeButton);

            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            this.Content = root;

            this.Loaded += this.WhenLoaded;
        }

        private void WhenLoaded(object sender, RoutedEventArgs e)
        {
            this.RefreshDetails();
        }

        private void WhenWeekSelected(object sender, SelectionChangedEventArgs e)
        {
            if (this.isUpdatingWeekSelector)
            {
                return;
            }

            this.RefreshDetails();
        }

        private void WhenCopyScoreClicked(object sender, RoutedEventArgs e)
        {
            var rows = this.detailsGrid.ItemsSource as IList<ScoreDetailsRow> ?? new List<ScoreDetailsRow>();
            if (rows.Count == 0)
            {
                return;
            }

            var total = rows.Sum(r => r.Points);
            var builder = new StringBuilder();
            builder.AppendLine(string.Format("Total: {0}", total));
            foreach (var row in rows)
            {
                builder.AppendLine(string.Format("{0}: {1}pts ({2})", row.Player, row.Points, row.Details));
            }

            Clipboard.SetText(builder.ToString());
        }

        private void RefreshDetails()
        {
            if (this.players == null || this.players.Count == 0)
            {
                this.detailsGrid.ItemsSource = new List<ScoreDetailsRow>();
                if (this.totalScoreText != null)
                {
                    this.totalScoreText.Text = "0pts";
                }
                return;
            }

            var rows = new List<ScoreDetailsRow>();
            if (this.players.Count > 1)
            {
                var selectedWeek = this.GetSelectedWeek();
                foreach (var player in this.players.OrderBy(p => this.GetPositionOrder(p)).ThenBy(p => p.Name))
                {
                    var game = player != null && player.GameLog != null
                        ? player.GameLog.FirstOrDefault(g => g.Week == selectedWeek)
                        : null;

                    if (game == null)
                    {
                        continue;
                    }

                    rows.Add(new ScoreDetailsRow
                    {
                        Position = player.GetPositionOrBestGuess().ToString(),
                        Player = player.Name,
                        Week = game.Week,
                        Opponent = game.Opponent != null ? game.Opponent.TeamCode : "?",
                        Points = game.GetFanastyPoints(),
                        Details = game.GetFanastyPointsDetails() ?? "(no scoring details available)"
                    });
                }
            }
            else
            {
                var player = this.players[0];
                foreach (var game in player.GameLog.OrderBy(g => g.Week))
                {
                    rows.Add(new ScoreDetailsRow
                    {
                        Player = player.Name,
                        Week = game.Week,
                        Opponent = game.Opponent != null ? game.Opponent.TeamCode : "?",
                        Points = game.GetFanastyPoints(),
                        Details = game.GetFanastyPointsDetails() ?? "(no scoring details available)"
                    });
                }
            }

            this.detailsGrid.ItemsSource = rows;
            if (rows.Count > 0)
            {
                this.detailsGrid.SelectedIndex = 0;
            }

            if (this.totalScoreText != null)
            {
                this.totalScoreText.Text = string.Format("{0}pts", rows.Sum(r => r.Points));
            }

            this.UpdateWeekSelector();
        }

        private int GetSelectedWeek()
        {
            if (this.weekSelector == null)
            {
                return this.GetLatestWeek();
            }

            if (this.weekSelector.Items.Count == 0)
            {
                return this.GetLatestWeek();
            }

            if (this.weekSelector.SelectedItem == null)
            {
                this.weekSelector.SelectedIndex = 0;
            }

            var selectedValue = this.weekSelector.SelectedItem as string;
            int selectedWeek;
            if (selectedValue != null)
            {
                const string prefix = "Week ";
                if (selectedValue.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && int.TryParse(selectedValue.Substring(prefix.Length), out selectedWeek))
                {
                    return selectedWeek;
                }

                if (int.TryParse(selectedValue, out selectedWeek))
                {
                    return selectedWeek;
                }
            }

            return this.GetLatestWeek();
        }

        private void UpdateWeekSelector()
        {
            if (this.weekSelector == null)
            {
                return;
            }

            var currentSelection = this.weekSelector.SelectedItem as string;
            var weeks = this.players
                .Where(p => p != null && p.GameLog != null)
                .SelectMany(p => p.GameLog)
                .Select(g => g.Week)
                .Distinct()
                .OrderByDescending(w => w)
                .ToList();

            this.isUpdatingWeekSelector = true;
            try
            {
                this.weekSelector.Items.Clear();
                foreach (var week in weeks)
                {
                    this.weekSelector.Items.Add(string.Format("Week {0}", week));
                }

                if (this.weekSelector.Items.Count == 0)
                {
                    return;
                }

                var latestWeek = this.GetLatestWeek();
                if (!string.IsNullOrEmpty(currentSelection) && currentSelection.StartsWith("Week ") && weeks.Contains(int.Parse(currentSelection.Substring(5))))
                {
                    this.weekSelector.SelectedItem = currentSelection;
                }
                else if (weeks.Contains(latestWeek))
                {
                    this.weekSelector.SelectedItem = string.Format("Week {0}", latestWeek);
                }
                else
                {
                    this.weekSelector.SelectedIndex = 0;
                }
            }
            finally
            {
                this.isUpdatingWeekSelector = false;
            }
        }

        private int GetLatestWeek()
        {
            return this.players
                .Where(p => p != null && p.GameLog != null)
                .SelectMany(p => p.GameLog)
                .Select(g => g.Week)
                .DefaultIfEmpty(0)
                .Max();
        }

        private int GetPositionOrder(NFLPlayer player)
        {
            if (player == null)
            {
                return 99;
            }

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

        private class ScoreDetailsRow
        {
            public string Position { get; set; }
            public string Player { get; set; }
            public int Week { get; set; }
            public string Opponent { get; set; }
            public int Points { get; set; }
            public string Details { get; set; }
        }
    }
}
