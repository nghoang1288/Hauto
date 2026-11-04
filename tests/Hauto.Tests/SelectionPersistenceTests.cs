using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Hauto.Model;
using Hauto.ViewModel;
using Newtonsoft.Json;
using Xunit;

namespace Hauto.Tests
{
    public class SelectionPersistenceTests
    {
        [Fact]
        public void SettingData_SelectedDevices_SerializesAndDeserializesCorrectly()
        {
            var data = new SettingData
            {
                SelectedDevices = new List<string> { "E7 3ml 3", "E7-2ml top", "emulator-5554" }
            };

            string json = JsonConvert.SerializeObject(data);
            var deserialized = JsonConvert.DeserializeObject<SettingData>(json);

            Assert.NotNull(deserialized);
            Assert.Equal(3, deserialized.SelectedDevices.Count);
            Assert.Contains("E7 3ml 3", deserialized.SelectedDevices);
            Assert.Contains("E7-2ml top", deserialized.SelectedDevices);
            Assert.Contains("emulator-5554", deserialized.SelectedDevices);
        }

        [Fact]
        public void RestoreSelectedDevices_MarksMatchingProfilesAsSelected()
        {
            var viewModel = new MainViewModel();
            viewModel.SettingData.SelectedDevices = new List<string> { "Device_A", "127.0.0.1:16576" };

            var profile1 = new ProfileDetail { Name = "Device_A", Serial = "emulator-5554", IsSelected = false };
            var profile2 = new ProfileDetail { Name = "Device_B", Serial = "127.0.0.1:16576", IsSelected = false };
            var profile3 = new ProfileDetail { Name = "Device_C", Serial = "emulator-5558", IsSelected = false };

            viewModel.Profiles = new ObservableCollection<ProfileDetail> { profile1, profile2, profile3 };

            viewModel.RestoreSelectedDevices();

            Assert.True(profile1.IsSelected, "Device_A should be selected (matched by Name)");
            Assert.True(profile2.IsSelected, "Device_B should be selected (matched by Serial)");
            Assert.False(profile3.IsSelected, "Device_C should NOT be selected");
        }

        [Fact]
        public void SyncSelectedDevicesToSettings_CapturesCheckedProfiles()
        {
            var viewModel = new MainViewModel();
            var profile1 = new ProfileDetail { Name = "Alpha", Serial = "127.0.0.1:5555", IsSelected = true };
            var profile2 = new ProfileDetail { Name = "Beta", Serial = "127.0.0.1:5557", IsSelected = false };
            var profile3 = new ProfileDetail { Name = "Gamma", Serial = "127.0.0.1:5559", IsSelected = true };

            viewModel.Profiles = new ObservableCollection<ProfileDetail> { profile1, profile2, profile3 };

            viewModel.SyncSelectedDevicesToSettings();

            Assert.NotNull(viewModel.SettingData.SelectedDevices);
            Assert.Equal(2, viewModel.SettingData.SelectedDevices.Count);
            Assert.Contains("Alpha", viewModel.SettingData.SelectedDevices);
            Assert.Contains("Gamma", viewModel.SettingData.SelectedDevices);
            Assert.DoesNotContain("Beta", viewModel.SettingData.SelectedDevices);
        }
    }
}
