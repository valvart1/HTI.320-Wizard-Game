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
        public void IrTip_IsAFlagOfTheCommandsThatEstimateTheWand()
        {
            foreach (string[] args in new[]
                     {
                         new[] { "run", "--ir-tip" }, new[] { "--ir-tip" }, new[] { "record", "x.rec", "--ir-tip" },
                         new[] { "replay", "x.rec", "--ir-tip" }, new[] { "eval", "x.rec", "--ir-tip" },
                         new[] { "segments", "x.rec", "--out", "y.jsonl", "--ir-tip" }, new[] { "run", "--IR-TIP" },
                     })
            {
                Assert.True(CommandLine.Parse(args).Has("ir-tip"), string.Join(" ", args));
            }
            // Off by default: without it the bridge behaves exactly as before.
            foreach (string[] args in new[] { new[] { "run" }, new string[0], new[] { "replay", "x.rec" }, new[] { "eval", "x.rec" } })
                Assert.False(CommandLine.Parse(args).Has("ir-tip"), string.Join(" ", args));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "train", "t.txt", "x.rec", "--ir-tip" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "synth", "x.rec", "circle", "--ir-tip" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "listen", "--ir-tip" }));
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--ir-tip=yes" }));
            Assert.Equal("--ir-tip does not take a value", ex.Message);
        }

        [Theory]
        [InlineData("0.4", 0.4f)]
        [InlineData("0,4", 0.4f)]
        [InlineData("0.37", 0.37f)]
        [InlineData("0.2", 0.2f)]
        [InlineData("0.8", 0.8f)]
        public void WandLength_FixesTheDetectorsLength(string text, float meters)
        {
            using (CultureScope.Finnish())
            {
                Assert.Equal(meters, CommandLine.Parse(new[] { "run", "--ir-tip", "--wand-length", text }).GetWandLength());
                Assert.Equal(meters, CommandLine.Parse(new[] { "--wand-length=" + text, "--ir-tip" }).GetWandLength());
                Assert.Equal(meters, CommandLine.Parse(new[] { "record", "x.rec", "--ir-tip", "--wand-length", text }).GetWandLength());
            }
        }

        [Theory]
        [InlineData("0.19")]
        [InlineData("0.81")]
        [InlineData("0")]
        [InlineData("-0.4")]
        [InlineData("40")]        // centimeters by mistake
        [InlineData("abc")]
        [InlineData("")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        public void WandLength_OutsideTheRange_IsAUsageError(string text)
        {
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--ir-tip", "--wand-length", text }).GetWandLength());
            Assert.Equal("--wand-length must be a number from 0.2 to 0.8, not '" + text + "'", ex.Message);
        }

        [Fact]
        public void WandLength_OnlyWithIrTip_AndOnlyLive()
        {
            Assert.Null(CommandLine.Parse(new[] { "run", "--ir-tip" }).GetWandLength()); // null = the detector calibrates it
            Assert.Null(CommandLine.Parse(new[] { "run" }).GetWandLength());

            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--wand-length", "0.4" }).GetWandLength());
            Assert.Equal("--wand-length only works together with --ir-tip or --ir-record", ex.Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--wand-length", "0.4" }).GetWandLength());

            ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--ir-tip", "--wand-length" }));
            Assert.Equal("--wand-length needs a value", ex.Message);

            // Offline the tips carry the length they were recorded with: replay, eval and segments do not take it.
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--ir-tip", "--wand-length", "0.4" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "eval", "x.rec", "--ir-tip", "--wand-length", "0.4" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "segments", "x.rec", "--out", "y.jsonl", "--ir-tip", "--wand-length", "0.4" }));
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
