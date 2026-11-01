using Hauto.Model;
using Hauto.ViewModel;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Hauto
{
    public partial class MainWindow : Window
    {
        private MainViewModel? ViewModel;

        public MainWindow()
        {
            InitializeComponent();
            ViewModel = new MainViewModel();
            DataContext = ViewModel;
            RestoreWindowBounds();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            SaveWindowBounds();
            ViewModel?.SaveData();
            ViewModel?.Dispose();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveWindowBounds();
            ViewModel?.SaveData();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null)
            {
                ViewModel = new MainViewModel();
                DataContext = ViewModel;
                RestoreWindowBounds();
            }

            Dispatcher.InvokeAsync(() =>
            {
                dataGrid?.UpdateLayout();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (IsLoaded && WindowState != WindowState.Minimized)
            {
                SaveWindowBounds();
            }
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            if (IsLoaded && WindowState != WindowState.Minimized)
            {
                SaveWindowBounds();
            }
        }

        private void RestoreWindowBounds()
        {
            if (ViewModel?.SettingData == null)
            {
                return;
            }

            var setting = ViewModel.SettingData;
            if (setting.WindowWidth >= MinWidth && setting.WindowHeight >= MinHeight &&
                IsWindowVisibleOnAnyScreen(setting.WindowLeft, setting.WindowTop, setting.WindowWidth, setting.WindowHeight))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = setting.WindowLeft;
                Top = setting.WindowTop;
                Width = setting.WindowWidth;
                Height = setting.WindowHeight;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            if (setting.WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
        }

        private void SaveWindowBounds()
        {
            if (ViewModel?.SettingData == null)
            {
                return;
            }

            if (WindowState == WindowState.Minimized)
            {
                var rb = RestoreBounds;
                if (!double.IsNaN(rb.Width) && rb.Width >= MinWidth && rb.Left > -10000 && rb.Top > -10000)
                {
                    ViewModel.SettingData.WindowLeft = rb.Left;
                    ViewModel.SettingData.WindowTop = rb.Top;
                    ViewModel.SettingData.WindowWidth = rb.Width;
                    ViewModel.SettingData.WindowHeight = rb.Height;
                }
                return;
            }

            var setting = ViewModel.SettingData;
            if (WindowState == WindowState.Maximized)
            {
                var rb = RestoreBounds;
                if (!double.IsNaN(rb.Width) && rb.Width >= MinWidth && rb.Left > -10000 && rb.Top > -10000)
                {
                    setting.WindowLeft = rb.Left;
                    setting.WindowTop = rb.Top;
                    setting.WindowWidth = rb.Width;
                    setting.WindowHeight = rb.Height;
                }
                setting.WindowState = WindowState.Maximized;
            }
            else if (WindowState == WindowState.Normal)
            {
                if (Left > -10000 && Top > -10000 && Width >= MinWidth && Height >= MinHeight &&
                    IsWindowVisibleOnAnyScreen(Left, Top, Width, Height))
                {
                    setting.WindowLeft = Left;
                    setting.WindowTop = Top;
                    setting.WindowWidth = Width;
                    setting.WindowHeight = Height;
                    setting.WindowState = WindowState.Normal;
                }
            }
        }

        public static bool IsWindowVisibleOnAnyScreen(double left, double top, double width, double height)
        {
            if (double.IsNaN(left) || double.IsNaN(top) || double.IsNaN(width) || double.IsNaN(height) || width <= 0 || height <= 0)
            {
                return false;
            }

            if (left <= -10000 || top <= -10000)
            {
                return false;
            }

            var windowRect = new Rect(left, top, width, height);
            var virtualScreenRect = new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);

            windowRect.Intersect(virtualScreenRect);
            return !windowRect.IsEmpty && windowRect.Width >= 100 && windowRect.Height >= 100;
        }

        private void dataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ViewModel == null)
            {
                return;
            }

            ViewModel.SelectedProfiles = dataGrid.SelectedItems.Cast<ProfileDetail>().ToList();
        }

        private void DataGridRow_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && !row.IsSelected)
            {
                row.IsSelected = true;
                row.Focus();
            }
        }

        private void DataGrid_RequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
        {
            // Ngăn chặn sự kiện tự động cuộn DataGrid khi click vào checkbox hoặc ô chọn, giữ cố định dòng đầu tiên (E7-3)
            e.Handled = true;
        }

        private void DataGrid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            if (e.Column.SortMemberPath == "Name")
            {
                e.Handled = true;
                var direction = (e.Column.SortDirection != System.ComponentModel.ListSortDirection.Ascending)
                    ? System.ComponentModel.ListSortDirection.Ascending
                    : System.ComponentModel.ListSortDirection.Descending;
                e.Column.SortDirection = direction;
                ViewModel?.SortByName(direction == System.ComponentModel.ListSortDirection.Ascending);
            }
            else if (e.Column.SortMemberPath == "Status")
            {
                e.Handled = true;
                var direction = (e.Column.SortDirection != System.ComponentModel.ListSortDirection.Ascending)
                    ? System.ComponentModel.ListSortDirection.Ascending
                    : System.ComponentModel.ListSortDirection.Descending;
                e.Column.SortDirection = direction;
                ViewModel?.SortByStatus(direction == System.ComponentModel.ListSortDirection.Ascending);
            }
        }

        private void WorkflowTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                WorkflowEditorHelper.HandleSmartIndent(textBox, e);
            }
        }

        private readonly Dictionary<CheckBox, (List<ProfileDetail> SubscribedItems, EventHandler<PropertyChangedEventArgs> Handler)> _groupCheckBoxSubscriptions = new();

        private void GroupHeaderCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox chk && chk.DataContext is CollectionViewGroup group)
            {
                var profiles = group.Items.OfType<ProfileDetail>().ToList();
                if (profiles.Count == 0) return;

                bool allSelected = profiles.All(p => p.IsSelected);
                bool targetState = !allSelected;

                foreach (var profile in profiles)
                {
                    profile.IsSelected = targetState;
                }

                chk.IsChecked = targetState;
                e.Handled = true;
            }
        }

        private void GroupHeaderCheckBox_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox chk && chk.DataContext is CollectionViewGroup group)
            {
                UpdateGroupCheckBoxState(chk, group);

                UnsubscribeGroupCheckBox(chk);

                EventHandler<PropertyChangedEventArgs> handler = (s, args) =>
                {
                    if (args.PropertyName == nameof(ProfileDetail.IsSelected))
                    {
                        Dispatcher.InvokeAsync(() => UpdateGroupCheckBoxState(chk, group));
                    }
                };

                var items = group.Items.OfType<ProfileDetail>().ToList();
                foreach (var item in items)
                {
                    PropertyChangedEventManager.AddHandler(item, handler, nameof(ProfileDetail.IsSelected));
                }

                _groupCheckBoxSubscriptions[chk] = (items, handler);
            }
        }

        private void GroupHeaderCheckBox_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox chk)
            {
                UnsubscribeGroupCheckBox(chk);
            }
        }

        private void UnsubscribeGroupCheckBox(CheckBox chk)
        {
            if (_groupCheckBoxSubscriptions.TryGetValue(chk, out var entry))
            {
                foreach (var item in entry.SubscribedItems)
                {
                    PropertyChangedEventManager.RemoveHandler(item, entry.Handler, nameof(ProfileDetail.IsSelected));
                }
                _groupCheckBoxSubscriptions.Remove(chk);
            }
        }

        private void UpdateGroupCheckBoxState(CheckBox chk, CollectionViewGroup group)
        {
            var profiles = group.Items.OfType<ProfileDetail>().ToList();
            if (profiles.Count == 0)
            {
                chk.IsChecked = false;
                return;
            }

            int selectedCount = profiles.Count(p => p.IsSelected);
            if (selectedCount == 0)
            {
                chk.IsChecked = false;
            }
            else if (selectedCount == profiles.Count)
            {
                chk.IsChecked = true;
            }
            else
            {
                chk.IsChecked = null;
            }
        }

        private void RowCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is DependencyObject d)
            {
                var groupItem = FindVisualAncestor<GroupItem>(d);
                if (groupItem != null && groupItem.DataContext is CollectionViewGroup group)
                {
                    var exp = FindVisualChild<Expander>(groupItem);
                    var header = exp?.Header as DependencyObject;
                    var chk = header != null ? FindVisualChild<CheckBox>(header) : null;
                    if (chk != null)
                    {
                        UpdateGroupCheckBoxState(chk, group);
                    }
                }
            }
        }

        private static T? FindVisualAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T match) return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                var descendant = FindVisualChild<T>(child);
                if (descendant != null) return descendant;
            }
            return null;
        }
    }
}
