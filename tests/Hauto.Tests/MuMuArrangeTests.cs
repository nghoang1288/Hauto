using System;
using System.Collections.Generic;
using System.Drawing;
using Hauto.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Hauto.Tests
{
    public class MuMuArrangeTests
    {
        [Fact]
        public void CalculateLayout_TwoEmulators_LargeScreen_ReturnsTwoColumns()
        {
            // 2 emulators trên màn hình 2560x1440 => 2 columns (1 hàng)
            int windowCount = 2;
            int screenWidth = 2560;
            int screenHeight = 1440;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.False(isPhoneRemote);
            Assert.Equal(2, columns);
            Assert.Equal(2, placements.Count);

            // Cả 2 cùng hàng 0
            Assert.Equal(0, placements[0].Row);
            Assert.Equal(0, placements[0].Column);
            Assert.Equal(0, placements[0].X);
            Assert.Equal(0, placements[0].Y);
            Assert.Equal(1280, placements[0].Width);

            Assert.Equal(0, placements[1].Row);
            Assert.Equal(1, placements[1].Column);
            Assert.Equal(1280, placements[1].X);
            Assert.Equal(0, placements[1].Y);
            Assert.Equal(1280, placements[1].Width);
        }

        [Fact]
        public void CalculateLayout_ThreeEmulators_FhdScreen_ReturnsThreeColumns()
        {
            // 3 emulators trên màn hình 1920x1080 => 3 columns (1 hàng)
            int windowCount = 3;
            int screenWidth = 1920;
            int screenHeight = 1080;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.False(isPhoneRemote);
            Assert.Equal(3, columns);
            Assert.Equal(3, placements.Count);

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(0, placements[i].Row);
                Assert.Equal(i, placements[i].Column);
                Assert.Equal(640, placements[i].Width);
                Assert.Equal(i * 640, placements[i].X);
                Assert.Equal(0, placements[i].Y);
            }
        }

        [Fact]
        public void CalculateLayout_FourEmulators_FhdScreen_ReturnsThreeColumnsTwoRows()
        {
            // 4 emulators trên màn hình 1920x1080 => 3 columns, 2 rows
            int windowCount = 4;
            int screenWidth = 1920;
            int screenHeight = 1080;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.False(isPhoneRemote);
            Assert.Equal(3, columns);
            Assert.Equal(4, placements.Count);

            // 3 máy ở hàng 0
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(0, placements[i].Row);
                Assert.Equal(i, placements[i].Column);
                Assert.Equal(i * 640, placements[i].X);
                Assert.Equal(0, placements[i].Y);
            }

            // Máy thứ 4 ở hàng 1, cột 0
            Assert.Equal(1, placements[3].Row);
            Assert.Equal(0, placements[3].Column);
            Assert.Equal(0, placements[3].X);
            Assert.Equal(placements[0].Height, placements[3].Y);
        }

        [Fact]
        public void CalculateLayout_OneEmulator_ReturnsOneColumn()
        {
            // 1 emulator => 1 column
            int windowCount = 1;
            int screenWidth = 1920;
            int screenHeight = 1080;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.False(isPhoneRemote);
            Assert.Equal(1, columns);
            Assert.Single(placements);
            Assert.Equal(0, placements[0].Row);
            Assert.Equal(0, placements[0].Column);
            Assert.Equal(0, placements[0].X);
            Assert.Equal(0, placements[0].Y);
            Assert.Equal(screenWidth, placements[0].Width);
        }

        [Fact]
        public void CalculateLayout_PhoneRemotePortrait_ReturnsOneColumn()
        {
            // Remote điện thoại dọc (1080x1920) => 1 column
            int windowCount = 3;
            int screenWidth = 1080;
            int screenHeight = 1920;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.True(isPhoneRemote);
            Assert.Equal(1, columns);
            Assert.Equal(3, placements.Count);

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(i, placements[i].Row);
                Assert.Equal(0, placements[i].Column);
                Assert.Equal(0, placements[i].X);
                Assert.Equal(1080, placements[i].Width);
            }
        }

        [Fact]
        public void CalculateLayout_PhoneRemoteLandscapeSmallRes_ReturnsOneColumn()
        {
            // Remote điện thoại ngang độ phân giải nhỏ (1024x768 < 1200) => 1 column
            int windowCount = 2;
            int screenWidth = 1024;
            int screenHeight = 768;
            int screenLeft = 0;
            int screenTop = 0;

            var placements = MuMuArrangeService.CalculateLayout(
                windowCount, screenWidth, screenHeight, screenLeft, screenTop,
                out bool isPhoneRemote, out int columns);

            Assert.True(isPhoneRemote);
            Assert.Equal(1, columns);
            Assert.Equal(2, placements.Count);

            Assert.Equal(0, placements[0].Row);
            Assert.Equal(0, placements[0].Column);
            Assert.Equal(1, placements[1].Row);
            Assert.Equal(0, placements[1].Column);
        }

        [Theory]
        [InlineData(1, 1920, 1080, 0, 0)]
        [InlineData(2, 2560, 1440, 10, 20)]
        [InlineData(3, 1920, 1080, 0, 0)]
        [InlineData(4, 1920, 1080, 50, 50)]
        [InlineData(6, 3840, 2160, 0, 0)]
        [InlineData(2, 1080, 1920, 0, 0)]
        [InlineData(3, 1024, 768, 0, 0)]
        public void CalculateLayout_NoOverlap_And_WithinBounds(int count, int w, int h, int left, int top)
        {
            var placements = MuMuArrangeService.CalculateLayout(
                count, w, h, left, top,
                out _, out _);

            Assert.Equal(count, placements.Count);

            // Kiểm tra từng cửa sổ nằm trong bounds màn hình
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                Assert.True(p.X >= left, $"Window {i} X {p.X} < left {left}");
                Assert.True(p.Y >= top, $"Window {i} Y {p.Y} < top {top}");
                Assert.True(p.X + p.Width <= left + w, $"Window {i} Right {p.X + p.Width} > right {left + w}");
                Assert.True(p.Y + p.Height <= top + h, $"Window {i} Bottom {p.Y + p.Height} > bottom {top + h}");
            }

            // Kiểm tra các cửa sổ không đè chéo nhau (diện tích giao nhau bằng 0)
            for (int i = 0; i < placements.Count; i++)
            {
                var r1 = new Rectangle(placements[i].X, placements[i].Y, placements[i].Width, placements[i].Height);
                for (int j = i + 1; j < placements.Count; j++)
                {
                    var r2 = new Rectangle(placements[j].X, placements[j].Y, placements[j].Width, placements[j].Height);
                    var intersection = Rectangle.Intersect(r1, r2);
                    Assert.True(intersection.IsEmpty || intersection.Width == 0 || intersection.Height == 0,
                        $"Window {i} overlaps Window {j}: intersection={intersection}");
                }
            }
        }

        [Fact]
        public void CalculateLayout_ZeroCount_ReturnsEmpty()
        {
            var placements = MuMuArrangeService.CalculateLayout(
                0, 1920, 1080, 0, 0,
                out bool isPhoneRemote, out int columns);

            Assert.Empty(placements);
            Assert.False(isPhoneRemote);
            Assert.Equal(1, columns);
        }

        [Fact]
        public void ParseHwnd_HandlesHexAndDecimalValues()
        {
            Assert.Equal(new IntPtr(0x1234abcd), MuMuArrangeService.ParseHwnd(new JValue("0x1234abcd")));
            Assert.Equal(new IntPtr(0x000604ae), MuMuArrangeService.ParseHwnd(new JValue("000604AE")));
            Assert.Equal(new IntPtr(0x02930426), MuMuArrangeService.ParseHwnd(new JValue("02930426")));
            Assert.Equal(new IntPtr(65535), MuMuArrangeService.ParseHwnd(new JValue("65535")));
            Assert.Equal(new IntPtr(65535), MuMuArrangeService.ParseHwnd(new JValue(65535)));
            Assert.Equal(IntPtr.Zero, MuMuArrangeService.ParseHwnd(null));
            Assert.Equal(IntPtr.Zero, MuMuArrangeService.ParseHwnd(new JValue("")));
            Assert.Equal(IntPtr.Zero, MuMuArrangeService.ParseHwnd(new JValue("not_a_number")));
        }
    }
}
