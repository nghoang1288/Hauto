using System.Windows;

namespace Hauto
{
    public partial class GroupInputDialog : Window
    {
        public string ResultGroupName { get; private set; } = string.Empty;

        public GroupInputDialog(string currentGroup = "")
        {
            InitializeComponent();
            GroupNameBox.Text = currentGroup;
            Loaded += (s, e) =>
            {
                GroupNameBox.Focus();
                GroupNameBox.SelectAll();
            };
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            ResultGroupName = GroupNameBox.Text.Trim();
            DialogResult = true;
            Close();
        }

        private void RemoveGroupButton_Click(object sender, RoutedEventArgs e)
        {
            ResultGroupName = "Mặc định";
            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
