using System.Collections.Generic;
using NUnit.Framework;
using QolCraft.Logic;

namespace QolCraft.Tests
{
    public class RulesTests
    {
        [TestCase("[private]", true)]
        [TestCase("Private", true)]
        [TestCase("Iron (private)", true)]
        [TestCase("my PRIVATE stash", true)]
        [TestCase("ore [PRIVATE] 2", true)]
        [TestCase("Deprived", false)]
        [TestCase("privateer", false)]
        [TestCase("private2", false)]
        [TestCase("Iron", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void PrivateTag_MatchesTagAndBareWholeWord(string label, bool expected)
        {
            Assert.That(PrivateTag.IsPrivate(label), Is.EqualTo(expected));
        }

        [Test]
        public void PrivateTag_CustomTagMatchesLiteralAndInnerWord()
        {
            Assert.That(PrivateTag.IsPrivate("loot [mine]", "[mine]"), Is.True);
            Assert.That(PrivateTag.IsPrivate("Mine", "[mine]"), Is.True);
            Assert.That(PrivateTag.IsPrivate("minerals", "[mine]"), Is.False);
            Assert.That(PrivateTag.IsPrivate("private", "[mine]"), Is.False);
        }

        [Test]
        public void Classifier_LockerIsCommunal()
        {
            Assert.That(ContainerClassifier.Classify(true, true, true, new[] { "InventoryAssociatedProxy", "ActionOpenable", "WorldObjectText", "TextProxy", "InventorySetFirstItemAsLinked", "LinkedGroupsProxy" }),
                Is.EqualTo(ContainerRole.CommunalStorage));
        }

        [TestCase("MachineGenerator")]
        [TestCase("MachineAutoCrafter")]
        public void Classifier_OutputOnlyProducersArePullOnly(string machine)
        {
            Assert.That(ContainerClassifier.Classify(true, true, true, new[] { "InventoryAssociated", "ActionOpenable", machine }),
                Is.EqualTo(ContainerRole.ProducerOutput));
        }

        [TestCase("MachineGrowerBase")]
        [TestCase("MachineGrowerVegetationHarvestable")]
        [TestCase("MachineConvertRecipe")]
        [TestCase("MachineDestructInventoryIfFull")]
        [TestCase("MachineDisintegrator")]
        [TestCase("MachineOptimizer")]
        [TestCase("MachineDroneStation")]
        [TestCase("MachineRocketBackAndForthTrade")]
        [TestCase("InventoryLockContent")]
        [TestCase("InventoryShowContent")]
        [TestCase("InventoryChangeMaterial")]
        [TestCase("InventoryBehaviourAddedByAFutureUpdate")]
        [TestCase("InventoryFromScene")]
        [TestCase("InventoryAuthorizedGroups")]
        [TestCase("WorldUnitGenerationViaInventory")]
        [TestCase("MachineSomethingAddedByAFutureUpdate")]
        public void Classifier_HazardsAndUnknownMachinesAreExcluded(string hazard)
        {
            Assert.That(ContainerClassifier.Classify(true, true, true, new[] { "InventoryAssociated", "ActionOpenable", hazard }),
                Is.EqualTo(ContainerRole.Excluded));
        }

        // Hand-declared expectations for the real prefab table of game build 27285103. Every
        // inventory-bearing prefab not named here must be Excluded (growers, converters,
        // shredders, bins, display stands, filtered containers, rockets, world loot).
        private static readonly string[] ExpectedCommunal =
        {
            "Container1", "Container2", "Container3", "Locker1", "Fridge1", "Counter1", "Counter2", "Vault1",
            "Escape_Pod_Interplanetary", "Escape_Pod_InterplanetaryWithCraftingStation",
        };

        private static readonly string[] ExpectedProducers =
        {
            "AutoCrafter1", "Biodome2", "Ecosystem1", "GasExtractor1", "GasExtractor2", "HarvestingRobot1",
            "LightningCollector1", "LightningCollector2", "LightningCollector3", "MagnetarWaterCollector1",
            "OreExtractor1", "OreExtractor2", "OreExtractor3", "PlasmaCollector1", "PlasmaCollector2",
            "PlasmaCollector3", "PlasmaCollector4", "ReactivableFoodGenerator", "ReactivableOreExtractor2Aluminium",
            "ReactivableOreExtractor2Ice", "ReactivableOreExtractor2RocketReactor", "SilkGenerator1",
            "ToxicWaterCollector1", "ToxicWaterCollector2", "ToxicWaterCollector3", "WaterCollector1",
            "WaterCollector2", "WaterLifeCollector1",
        };

        [Test]
        public void Classifier_MatchesEveryRealPrefabOfTheInspectedBuild()
        {
            var communal = new System.Collections.Generic.List<string>();
            var producers = new System.Collections.Generic.List<string>();
            foreach (var prefab in PrefabFixtures.All)
            {
                ContainerRole role = ContainerClassifier.Classify(true, true, prefab.Opens, prefab.Components.Split(' '), out string reason);
                Assert.That(reason, Is.Not.Empty, prefab.Name);
                if (role == ContainerRole.CommunalStorage)
                {
                    communal.Add(prefab.Name);
                }
                else if (role == ContainerRole.ProducerOutput)
                {
                    producers.Add(prefab.Name);
                }
            }

            Assert.That(PrefabFixtures.All.Length, Is.GreaterThan(100), "fixture table went missing");
            Assert.That(communal, Is.EquivalentTo(ExpectedCommunal));
            Assert.That(producers, Is.EquivalentTo(ExpectedProducers));
        }

        [TestCase("Destructor1")]
        [TestCase("Trashcan1")]
        [TestCase("RecyclingMachine")]
        [TestCase("VegetableGrower1")]
        [TestCase("VegeTube2")]
        [TestCase("VegetubeOutside1")]
        [TestCase("GeneticManipulator1")]
        [TestCase("GeneticExtractor1")]
        [TestCase("OreBreaker1")]
        [TestCase("DisplayCase")]
        [TestCase("Beehive1")]
        [TestCase("WorldCanister")]
        [TestCase("DroneStation1")]
        public void Classifier_KeepsRealHazardPrefabsExcluded(string name)
        {
            var prefab = System.Array.Find(PrefabFixtures.All, p => p.Name == name);
            Assert.That(prefab.Name, Is.EqualTo(name), "prefab missing from the fixture table");
            Assert.That(ContainerClassifier.Classify(true, true, prefab.Opens, prefab.Components.Split(' ')), Is.EqualTo(ContainerRole.Excluded));
        }

        [Test]
        public void Classifier_ExplainsItsVerdict()
        {
            ContainerClassifier.Classify(true, true, true, new[] { "ActionOpenable", "InventoryAuthorizedGroups" }, out string hazard);
            ContainerClassifier.Classify(true, true, true, new[] { "ActionOpenable", "MachineNew" }, out string unknown);
            ContainerClassifier.Classify(true, false, true, new[] { "ActionOpenable" }, out string noInventory);
            Assert.That(hazard, Is.EqualTo("hazard InventoryAuthorizedGroups"));
            Assert.That(unknown, Is.EqualTo("unrecognised machine MachineNew"));
            Assert.That(noInventory, Is.EqualTo("no linked inventory"));
        }

        [Test]
        public void Classifier_HazardBeatsProducer_AndWorldLootIsExcluded()
        {
            Assert.That(ContainerClassifier.Classify(true, true, true, new[] { "MachineGenerator", "MachineGrowerBase" }), Is.EqualTo(ContainerRole.Excluded));
            Assert.That(ContainerClassifier.Classify(false, true, true, new[] { "InventoryAssociated", "ActionOpenable" }), Is.EqualTo(ContainerRole.Excluded));
            Assert.That(ContainerClassifier.Classify(true, false, true, new[] { "ActionOpenable" }), Is.EqualTo(ContainerRole.Excluded));
            Assert.That(ContainerClassifier.Classify(true, true, false, new[] { "InventoryAssociated" }), Is.EqualTo(ContainerRole.Excluded));
        }

        private static Dictionary<ulong, uint> Watch(params (ulong, uint)[] entries)
        {
            var d = new Dictionary<ulong, uint>();
            foreach ((ulong id, uint count) in entries)
            {
                d[id] = count;
            }
            return d;
        }

        [Test]
        public void Watchers_PlainLocker_OpenByAnotherGuestIsBusy()
        {
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((2, 1)), requesterClientId: 1, hostClientId: 0, hostHasUiOpen: false), Is.True);
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((1, 1)), 1, 0, false), Is.False, "the requester's own open view is not busy");
            Assert.That(WatcherRules.IsOpenByOtherPeer(null, 1, 0, false), Is.False);
        }

        [Test]
        public void Watchers_PermanentDisplayWatchesAreNotBusy()
        {
            // Display locker: every client holds one permanent watch.
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((0, 1), (1, 1), (2, 1)), 1, 0, false), Is.False);
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((0, 1), (1, 1), (2, 2)), 1, 0, false), Is.True, "guest 2 opened the UI");
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((0, 2), (1, 1), (2, 1)), 1, 0, true), Is.True, "host opened the UI");
            Assert.That(WatcherRules.IsOpenByOtherPeer(Watch((0, 2), (1, 1), (2, 1)), 0, 0, true), Is.False, "host requesting with its own view open");
        }

        [TestCase("Null", false, true)]
        [TestCase("Equipment", false, true)]
        [TestCase("Container", false, true)]
        [TestCase("Container", true, false)]
        [TestCase("Chat", false, false)]
        [TestCase("TextInput", false, false)]
        [TestCase("Pause", false, false)]
        [TestCase("Options", false, false)]
        [TestCase("Craft", false, false)]
        [TestCase("SomeFutureWindow", false, false)]
        [TestCase(null, false, false)]
        public void SafeUi_AllowlistOnly(string ui, bool textFocused, bool expected)
        {
            Assert.That(SafeUiPolicy.Allows(ui, textFocused), Is.EqualTo(expected));
        }

        [Test]
        public void BuildInfo_ComposesDisplayVersion()
        {
            Assert.That(BuildInfo.Compose("0.2.0", "b7.abc1234"), Is.EqualTo("0.2.0+b7.abc1234"));
            Assert.That(BuildInfo.Compose("0.2.0", ""), Is.EqualTo("0.2.0"));
        }

        [Test]
        public void SaveKey_IsFileSafeAndHidesHostIdentity()
        {
            Assert.That(SaveKey.ForLocalSave("Qol Test/1"), Is.EqualTo("save-Qol_Test_1"));
            string guest = SaveKey.ForGuest("76561190000000000");
            Assert.That(guest, Does.StartWith("guest-").And.Not.Contain("7656119"));
            Assert.That(SaveKey.ForGuest("76561190000000000"), Is.EqualTo(guest), "stable across sessions");
        }
    }
}
