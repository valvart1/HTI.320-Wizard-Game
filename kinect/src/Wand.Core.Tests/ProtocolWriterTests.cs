using System.Collections.Concurrent;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Wand.Core.Tests
{
    /// <summary>Exact strings from PROTOCOL.md, built under the Finnish culture (decimal comma, U+2212 minus).</summary>
    public class ProtocolWriterTests
    {
        [Fact]
        public void WandMessage()
        {
            using (CultureScope.Finnish())
            {
                var writer = new ProtocolWriter();
                var pose = new WandPose
                {
                    Time = 27.034,
                    Tracked = true,
                    Position = new Vec3(0.312f, 0.104f, 0.455f),
                    Direction = new Vec3(0.120f, 0.310f, 0.943f),
                    ScreenX = 0.760f,
                    ScreenY = 0.560f,
                    Speed = 1.234f,
                };
                Assert.Equal(
                    "{\"type\":\"wand\",\"seq\":1,\"t\":27.034,\"tracked\":true,\"pos\":[0.312,0.104,0.455],\"dir\":[0.120,0.310,0.943],\"screen\":[0.760,0.560],\"speed\":1.234}",
                    writer.Wand(pose));
            }
        }

        [Fact]
        public void WandMessageWithNegativeNumbersAndNotTracked()
        {
            using (CultureScope.Finnish())
            {
                var writer = new ProtocolWriter();
                var pose = new WandPose
                {
                    Time = 0.5,
                    Tracked = false,
                    Position = new Vec3(-0.5f, -0.25f, -1.0f),
                    Direction = new Vec3(-0.6f, 0f, 0.8f),
                    ScreenX = 0f,
                    ScreenY = 1f,
                    Speed = 0f,
                };
                Assert.Equal(
                    "{\"type\":\"wand\",\"seq\":1,\"t\":0.500,\"tracked\":false,\"pos\":[-0.500,-0.250,-1.000],\"dir\":[-0.600,0.000,0.800],\"screen\":[0.000,1.000],\"speed\":0.000}",
                    writer.Wand(pose));
            }
        }

        [Fact]
        public void CastStartMessage()
        {
            using (CultureScope.Finnish())
            {
                Assert.Equal("{\"type\":\"cast_start\",\"seq\":1,\"t\":27.067}", new ProtocolWriter().CastStart(27.067));
            }
        }

        [Fact]
        public void SpellMessage()
        {
            using (CultureScope.Finnish())
            {
                var e = new GestureEvent
                {
                    Kind = GestureEventKind.Recognized, Time = 27.901, Gesture = "circle", Spell = "shield",
                    Confidence = 0.912f, Duration = 0.834f,
                };
                Assert.Equal(
                    "{\"type\":\"spell\",\"seq\":1,\"t\":27.901,\"gesture\":\"circle\",\"spell\":\"shield\",\"confidence\":0.912,\"duration\":0.834}",
                    new ProtocolWriter().Spell(e));
            }
        }

        [Fact]
        public void SpellIsLookedUpWhenTheEventHasNone()
        {
            var e = new GestureEvent { Kind = GestureEventKind.Recognized, Time = 1, Gesture = SpellBook.Zigzag, Confidence = 1f, Duration = 0.5f };
            Assert.Contains("\"spell\":\"lightning\"", new ProtocolWriter().Spell(e));
        }

        [Fact]
        public void CastFailMessage()
        {
            using (CultureScope.Finnish())
            {
                var e = new GestureEvent
                {
                    Kind = GestureEventKind.Failed, Time = 29.12, Gesture = "zigzag", Reason = "unrecognized",
                    Confidence = 0.412f, Duration = 0.7f,
                };
                Assert.Equal(
                    "{\"type\":\"cast_fail\",\"seq\":1,\"t\":29.120,\"reason\":\"unrecognized\",\"best\":\"zigzag\",\"confidence\":0.412,\"duration\":0.700}",
                    new ProtocolWriter().CastFail(e));
            }
        }

        [Fact]
        public void CastFailWithoutBestGestureOrReason()
        {
            var e = new GestureEvent { Kind = GestureEventKind.Failed, Time = 2, Gesture = null, Reason = "" };
            Assert.Equal(
                "{\"type\":\"cast_fail\",\"seq\":1,\"t\":2.000,\"reason\":\"unrecognized\",\"best\":\"\",\"confidence\":0.000,\"duration\":0.000}",
                new ProtocolWriter().CastFail(e));
        }

        [Fact]
        public void PlayerMessage()
        {
            using (CultureScope.Finnish())
            {
                Assert.Equal(
                    "{\"type\":\"player\",\"seq\":1,\"t\":3.200,\"present\":true,\"id\":\"72057594037930000\"}",
                    new ProtocolWriter().Player(3.2, true, 72057594037930000UL));
                Assert.Equal(
                    "{\"type\":\"player\",\"seq\":1,\"t\":4.000,\"present\":false,\"id\":\"18446744073709551615\"}",
                    new ProtocolWriter().Player(4.0, false, ulong.MaxValue));
            }
        }

        [Fact]
        public void StatusMessage()
        {
            using (CultureScope.Finnish())
            {
                // PROTOCOL.md's example shows "fps":29.8; we follow its "3 decimals" rule (same JSON number).
                Assert.Equal(
                    "{\"type\":\"status\",\"seq\":1,\"t\":30.000,\"sensor\":\"ok\",\"fps\":29.800,\"player\":true,\"version\":\"1\"}",
                    new ProtocolWriter().Status(30.0, ProtocolWriter.SensorOk, 29.8f, true));
                Assert.Equal(
                    "{\"type\":\"status\",\"seq\":1,\"t\":1.000,\"sensor\":\"unavailable\",\"fps\":0.000,\"player\":false,\"version\":\"1\"}",
                    new ProtocolWriter().Status(1.0, ProtocolWriter.SensorUnavailable, 0f, false));
            }
        }

        [Fact]
        public void FromGestureEventDispatchesByKind()
        {
            var writer = new ProtocolWriter();
            Assert.StartsWith("{\"type\":\"cast_start\",\"seq\":1,",
                writer.FromGestureEvent(new GestureEvent { Kind = GestureEventKind.CastStarted, Time = 1 }));
            Assert.StartsWith("{\"type\":\"spell\",\"seq\":2,",
                writer.FromGestureEvent(new GestureEvent { Kind = GestureEventKind.Recognized, Time = 2, Gesture = "thrust" }));
            Assert.StartsWith("{\"type\":\"cast_fail\",\"seq\":3,",
                writer.FromGestureEvent(new GestureEvent { Kind = GestureEventKind.Failed, Time = 3, Reason = "too_short" }));
            Assert.Equal(3, writer.LastSeq);
        }

        [Fact]
        public void SeqCountsUpAcrossMessageTypes()
        {
            var writer = new ProtocolWriter();
            Assert.Equal(0, writer.LastSeq);
            Assert.Contains("\"seq\":1,", writer.Status(0, "ok", 30f, false));
            Assert.Contains("\"seq\":2,", writer.Wand(new WandPose()));
            Assert.Contains("\"seq\":3,", writer.CastStart(0));
            Assert.Contains("\"seq\":4,", writer.Player(0, true, 1));
            Assert.Equal(4, writer.LastSeq);
        }

        [Fact]
        public void SeqIsUniqueWhenUsedFromManyThreads()
        {
            var writer = new ProtocolWriter();
            var seqs = new ConcurrentBag<long>();
            Parallel.For(0, 8000, i =>
            {
                string json = writer.CastStart(i);
                seqs.Add(long.Parse(Regex.Match(json, "\"seq\":(\\d+)").Groups[1].Value));
            });
            Assert.Equal(Enumerable.Range(1, 8000).Select(i => (long)i), seqs.OrderBy(s => s));
        }

        [Fact]
        public void NaNAndInfinityAreWrittenAsZeroAndNegativeZeroIsNormalized()
        {
            var pose = new WandPose
            {
                Time = double.NaN,
                Position = new Vec3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
                Direction = new Vec3(-0.0001f, -0f, 0f),
                Speed = float.NaN,
            };
            Assert.Equal(
                "{\"type\":\"wand\",\"seq\":1,\"t\":0.000,\"tracked\":false,\"pos\":[0.000,0.000,0.000],\"dir\":[0.000,0.000,0.000],\"screen\":[0.000,0.000],\"speed\":0.000}",
                new ProtocolWriter().Wand(pose));
        }

        [Fact]
        public void StringsAreEscaped()
        {
            var e = new GestureEvent { Kind = GestureEventKind.Recognized, Time = 0, Gesture = "a\"b\\c\nd\u0001ä", Spell = "x" };
            string json = new ProtocolWriter().Spell(e);
            Assert.Contains("\"gesture\":\"a\\\"b\\\\c\\nd\\u0001ä\"", json);
        }
    }
}
