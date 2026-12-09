using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BarcodePrint.WpfView.Addons
{
    public partial class RibbonFontManagerDialog : Window
    {
        public static readonly string[] DefaultRibbonFonts =
        {
            "궁서", "궁서체", "맑은 고딕", "바탕", "돋움", "HY견명조"
        };

        private readonly List<string> _allSystemFonts = new List<string>();
        private readonly ObservableCollection<string> _favoriteFonts = new ObservableCollection<string>();

        public List<string> ResultFonts { get; private set; }

        public RibbonFontManagerDialog(IEnumerable<string> currentFavorites)
        {
            InitializeComponent();

            if (currentFavorites != null)
            {
                foreach (var f in currentFavorites)
                {
                    if (!string.IsNullOrWhiteSpace(f) && !_favoriteFonts.Contains(f))
                        _favoriteFonts.Add(f);
                }
            }
            if (_favoriteFonts.Count == 0)
            {
                foreach (var f in DefaultRibbonFonts) _favoriteFonts.Add(f);
            }

            LstFavoriteFonts.ItemsSource = _favoriteFonts;
            LoadInstalledSystemFonts();
        }

        private void LoadInstalledSystemFonts()
        {
            _allSystemFonts.Clear();
            try
            {
                using (var col = new InstalledFontCollection())
                {
                    foreach (var fam in col.Families.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(fam.Name))
                            _allSystemFonts.Add(fam.Name);
                    }
                }
            }
            catch
            {
                _allSystemFonts.AddRange(DefaultRibbonFonts);
            }
            ApplySearchFilter();
        }

        private void ApplySearchFilter()
        {
            string kw = TxtFontSearch?.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(kw))
            {
                LstSystemFonts.ItemsSource = _allSystemFonts.ToList();
            }
            else
            {
                LstSystemFonts.ItemsSource = _allSystemFonts
                    .Where(f => f.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
            }
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            ApplySearchFilter();
        }

        private void AddSelectedSystemFont()
        {
            if (LstSystemFonts.SelectedItem is string fontName && !string.IsNullOrWhiteSpace(fontName))
            {
                if (!_favoriteFonts.Contains(fontName))
                {
                    _favoriteFonts.Add(fontName);
                }
                LstFavoriteFonts.SelectedItem = fontName;
                LstFavoriteFonts.ScrollIntoView(fontName);
            }
        }

        private void OnSystemFontDoubleClick(object sender, MouseButtonEventArgs e)
        {
            AddSelectedSystemFont();
        }

        private void OnAddFontClick(object sender, RoutedEventArgs e)
        {
            AddSelectedSystemFont();
        }

        private void OnRemoveFontClick(object sender, RoutedEventArgs e)
        {
            if (LstFavoriteFonts.SelectedItem is string fontName)
            {
                if (_favoriteFonts.Count <= 1)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_5d1ddc47"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                int idx = _favoriteFonts.IndexOf(fontName);
                _favoriteFonts.Remove(fontName);
                if (_favoriteFonts.Count > 0)
                {
                    LstFavoriteFonts.SelectedIndex = Math.Min(idx, _favoriteFonts.Count - 1);
                }
            }
        }

        private void OnMoveUpClick(object sender, RoutedEventArgs e)
        {
            int idx = LstFavoriteFonts.SelectedIndex;
            if (idx > 0)
            {
                _favoriteFonts.Move(idx, idx - 1);
                LstFavoriteFonts.SelectedIndex = idx - 1;
            }
        }

        private void OnMoveDownClick(object sender, RoutedEventArgs e)
        {
            int idx = LstFavoriteFonts.SelectedIndex;
            if (idx >= 0 && idx < _favoriteFonts.Count - 1)
            {
                _favoriteFonts.Move(idx, idx + 1);
                LstFavoriteFonts.SelectedIndex = idx + 1;
            }
        }

        private void OnResetDefaultClick(object sender, RoutedEventArgs e)
        {
            _favoriteFonts.Clear();
            foreach (var f in DefaultRibbonFonts)
                _favoriteFonts.Add(f);
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            ResultFonts = _favoriteFonts.ToList();
            DialogResult = true;
            Close();
        }
    }
}
