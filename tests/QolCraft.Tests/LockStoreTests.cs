using System.Linq;
using NUnit.Framework;
using QolCraft.Logic;

namespace QolCraft.Tests
{
    public class LockStoreTests
    {
        [Test]
        public void Toggle_IsStagedUntilCommit()
        {
            var store = new LockStore();
            Assert.That(store.Toggle(42), Is.True);
            Assert.That(store.IsLocked(42), Is.True);
            Assert.That(store.IsDirty, Is.True);
        }

        [Test]
        public void QuitWithoutSaving_RollsBackToLastSavedSidecar()
        {
            var store = new LockStore();
            store.Toggle(1);
            string sidecarOnDisk = store.Commit(new[] { 1, 2, 3 }); // game saved

            store.Toggle(2);   // lock a second item ...
            store.Toggle(1);   // ... and unlock the first, then quit without saving
            Assert.That(store.IsDirty, Is.True);

            store.Load(sidecarOnDisk); // reload the save
            Assert.That(store.IsLocked(1), Is.True);
            Assert.That(store.IsLocked(2), Is.False);
            Assert.That(store.IsDirty, Is.False);
        }

        [Test]
        public void SaveAndReload_PersistsLocks()
        {
            var store = new LockStore();
            store.Toggle(7);
            store.Toggle(9);
            string text = store.Commit(new[] { 7, 9 });

            var reloaded = new LockStore();
            reloaded.Load(text);
            Assert.That(reloaded.LiveIds.OrderBy(i => i), Is.EqualTo(new[] { 7, 9 }));
        }

        [Test]
        public void Commit_PrunesItemsNoLongerCarried()
        {
            var store = new LockStore();
            store.Toggle(7);
            store.Toggle(9);
            string text = store.Commit(new[] { 9 }); // item 7 was consumed or stored

            Assert.That(LockStore.Parse(text), Is.EqualTo(new[] { 9 }));
            Assert.That(store.IsLocked(7), Is.False);
        }

        [Test]
        public void Peek_WritesABackupSidecarWithoutCommitting()
        {
            var store = new LockStore();
            store.Toggle(7);
            store.Toggle(9);
            string backup = store.Peek(new[] { 9 });

            Assert.That(LockStore.Parse(backup), Is.EqualTo(new[] { 9 }));
            Assert.That(store.IsLocked(7), Is.True, "peeking never prunes");
            Assert.That(store.IsDirty, Is.True, "the save being played is still unsaved");
        }

        [Test]
        public void Parse_ToleratesGarbageAndMissingFile()
        {
            Assert.That(LockStore.Parse(null), Is.Empty);
            Assert.That(LockStore.Parse("# header\r\n12\r\nnot-a-number\n\n-5\n"), Is.EqualTo(new[] { 12, -5 }));
        }
    }
}
