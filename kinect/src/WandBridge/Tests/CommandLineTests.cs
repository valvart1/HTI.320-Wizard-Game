using System.IO;

namespace WandBridge.Tests
{
    /// <summary>Command line checks that must fail early with a one-line message instead of a stack trace.</summary>
    public class CommandLineTests
    {
        [Theory]
        [InlineData("bad|name.rec")]
        [InlineData(@"C:\kinect\x:y.rec")]
        [InlineData("a<b.rec")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(@"recordings\")]
        public void CheckPath_RefusesNamesThatCannotBeFiles(string path)
        {
            var ex = Assert.Throws<UsageException>(() => CommandLine.CheckPath(path));
            Assert.Contains("is not a valid file name", ex.Message);
        }

        [Theory]
        [InlineData("circle_01.rec")]
        [InlineData(@"recordings\circle_01.rec")]
        [InlineData(@"C:\kinect\tmp\session 2.rec")]
        [InlineData(@"..\faults\f_glitch.rec")]
        public void CheckPath_AcceptsOrdinaryNames(string path)
        {
            CommandLine.CheckPath(path);
        }

        [Fact]
        public void ExpandWildcards_BadPatternIsAUsageError()
        {
            Assert.Throws<UsageException>(() => OfflineRecording.ExpandWildcards(new[] { "a|b*.rec" }));
        }

        [Fact]
        public void Load_BadFileName_NamesTheFile()
        {
            var ex = Assert.Throws<InvalidDataException>(() => OfflineRecording.Load("no_such_file_here.rec"));
            Assert.StartsWith("no_such_file_here.rec: ", ex.Message);
        }

        [Fact]
        public void EmptyHost_IsRefused()
        {
            // Dns would resolve "" to this PC's own network address instead of 127.0.0.1.
            Assert.Throws<UsageException>(() => new UdpMessageSink("", 5065, null));
            Assert.Throws<UsageException>(() => new UdpMessageSink("  ", 5065, null));
        }

        [Fact]
        public void SkipMicCheck_IsAnOptionOfTheCommandsThatOpenTheKinect()
        {
            Assert.True(CommandLine.Parse(new[] { "run", "--skip-mic-check" }).Has("skip-mic-check"));
            Assert.True(CommandLine.Parse(new[] { "--skip-mic-check" }).Has("skip-mic-check")); // run is the default command
            Assert.True(CommandLine.Parse(new[] { "record", "x.rec", "--skip-mic-check", "--seconds", "3" }).Has("skip-mic-check"));
            Assert.False(CommandLine.Parse(new[] { "run" }).Has("skip-mic-check"));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--skip-mic-check" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--skip-mic-check=yes" }));
        }

        [Fact]
        public void SwipeFromRest_IsAFlagOfEveryCommandThatRecognizesSpells()
        {
            foreach (string[] args in new[]
                     {
                         new[] { "run", "--swipe-from-rest" }, new[] { "--swipe-from-rest" }, new[] { "replay", "x.rec", "--swipe-from-rest" },
                         new[] { "record", "x.rec", "--swipe-from-rest" }, new[] { "eval", "x.rec", "--swipe-from-rest" },
                         new[] { "segments", "x.rec", "--out", "y.jsonl", "--swipe-from-rest" },
                     })
            {
                Assert.True(CommandLine.Parse(args).Has("swipe-from-rest"), string.Join(" ", args));
            }
            Assert.False(CommandLine.Parse(new[] { "eval", "x.rec" }).Has("swipe-from-rest")); // off by default
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "train", "t.txt", "x.rec", "--swipe-from-rest" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--swipe-from-rest=yes" }));
        }

        [Fact]
        public void Numbers_AreParsedTheSameUnderTheFinnishCulture()
        {
            using (CultureScope.Finnish())
            {
                Assert.Equal(2.5, CommandLine.Parse(new[] { "replay", "x.rec", "--seconds", "2.5" }).GetSeconds());
                Assert.Equal(0.5, CommandLine.Parse(new[] { "replay", "x.rec", "--speed=0,5" }).GetDouble("speed", 1, 0.05, 100));
                Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--seconds", "-1" }).GetSeconds());
                Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--seconds", "abc" }).GetSeconds());
            }
        }
    }
}
