using System;
using System.Reflection;
using NUnit.Framework;

namespace PixelArena.EditorTests
{
    public sealed class PistolInputMcpTests
    {
        static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);

        [Test]
        public void PistolIsSemiAutomaticWithoutShotInterval()
        {
            var settings = RuntimeType("PixelArena.WeaponSettings");
            var weapons = (Array)settings.GetMethod("CreatePrototypeDefaults").Invoke(null, null);
            var pistol = weapons.GetValue(0);
            Assert.That((bool)settings.GetField("automatic").GetValue(pistol), Is.False);
            Assert.That((float)settings.GetField("shotInterval").GetValue(pistol), Is.Zero);
        }

        [Test]
        public void FirePressCountersPreserveBurstsAndRejectOversizedMessages()
        {
            var rules = RuntimeType("PixelArena.CombatInputRules");
            var record = rules.GetMethod("RecordFirePress");
            var queue = rules.GetMethod("QueueFirePresses");
            var isValid = rules.GetMethod("IsValidFirePressCount");
            byte pending = 0;
            for (int i = 0; i < 7; i++) pending = (byte)record.Invoke(null, new object[] { pending });
            Assert.That(pending, Is.EqualTo(7));

            int serverQueued = (int)queue.Invoke(null, new object[] { 0, (byte)3 });
            serverQueued = (int)queue.Invoke(null, new object[] { serverQueued, (byte)4 });
            Assert.That(serverQueued, Is.EqualTo(7));

            byte invalid = 17;
            Assert.That((bool)isValid.Invoke(null, new object[] { invalid }), Is.False);
            Assert.That((int)queue.Invoke(null, new object[] { serverQueued, invalid }), Is.EqualTo(serverQueued));
        }

        [Test]
        public void CombatCommandTransmitsPressCountInsteadOfHeldState()
        {
            var method = RuntimeType("PixelArena.PlayerCombat").GetMethod("CmdCombatInput",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            Assert.That(Array.ConvertAll(method.GetParameters(), p => p.ParameterType),
                Is.EqualTo(new[] { typeof(byte), typeof(bool), typeof(byte), typeof(bool) }));
        }
    }
}
