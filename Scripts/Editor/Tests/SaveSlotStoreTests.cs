//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;
using NUnit.Framework;
using ProtoBuf;

namespace UGS.Save.Tests
{
    /// <summary>
    /// 槽位清单、目录级原子提交、备份恢复与校验测试。
    /// </summary>
    public class SaveSlotStoreTests
    {
        private string _root;

        [SetUp]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "UGS.Save.SlotTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_root) && Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void SaveSlot_WritesManifestAndFiles()
        {
            string root = Path.Combine(_root, "Slots");
            using (SaveSlotStore store = new SaveSlotStore(root))
            {
                SaveMetadataV2 metadata = SaveMetadataV2.Create("slot_0", "Slot 0", "desc");
                metadata.SetTag("worldSeed", "42");
                metadata.CustomData = new byte[] { 1, 2, 3 };

                SaveOperationResult result = store.SaveSlot("slot_0", metadata, delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(7), new ProtobufBlobSerializer(), 1);
                    });

                    builder.WriteRaw("thumbnail.bin", new byte[] { 9, 9 });
                });

                Assert.IsTrue(result.Success, result.Error != null ? result.Error.Message : string.Empty);

                string manifestPath = Path.Combine(store.GetSlotPath("slot_0"), SaveSlotStore.ManifestFileName);
                Assert.IsTrue(File.Exists(manifestPath));

                SaveMetadataV2 loaded = store.LoadMetadata("slot_0");
                Assert.IsNotNull(loaded);
                Assert.AreEqual(2, loaded.Files.Count);
                Assert.AreEqual("42", loaded.Tags["worldSeed"]);
                Assert.AreEqual(3, loaded.CustomData.Length);
                Assert.Greater(loaded.TotalBytes, 0);

                string error;
                Assert.IsTrue(store.ValidateSlot("slot_0", out error), error);
                Assert.AreEqual(7, store.ReadEntry<SlotTestPayload>("slot_0", "core.sav", 1, new ProtobufBlobSerializer()).Id);
            }
        }

        [Test]
        public void SaveSlot_Overwrite_KeepsBackup_AndRestores()
        {
            string root = Path.Combine(_root, "Slots");
            using (SaveSlotStore store = new SaveSlotStore(root))
            {
                SaveOperationResult first = store.SaveSlot("slot_0", SaveMetadataV2.Create("slot_0"), delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(1), new ProtobufBlobSerializer(), 1);
                    });
                });
                Assert.IsTrue(first.Success, first.Error != null ? first.Error.Message : string.Empty);

                SaveOperationResult second = store.SaveSlot("slot_0", SaveMetadataV2.Create("slot_0", "new"), delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(2), new ProtobufBlobSerializer(), 1);
                    });
                });
                Assert.IsTrue(second.Success, second.Error != null ? second.Error.Message : string.Empty);
                Assert.IsTrue(store.HasBackup("slot_0"));

                Assert.AreEqual(2, store.ReadEntry<SlotTestPayload>("slot_0", "core.sav", 1, new ProtobufBlobSerializer()).Id);
                Assert.IsTrue(store.RestoreBackup("slot_0"));
                Assert.AreEqual(1, store.ReadEntry<SlotTestPayload>("slot_0", "core.sav", 1, new ProtobufBlobSerializer()).Id);
            }
        }

        [Test]
        public void SaveSlot_Delete_RemovesSlotAndBackup()
        {
            string root = Path.Combine(_root, "Slots");
            using (SaveSlotStore store = new SaveSlotStore(root))
            {
                store.SaveSlot("slot_0", SaveMetadataV2.Create("slot_0"), delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(1), new ProtobufBlobSerializer(), 1);
                    });
                });

                store.SaveSlot("slot_0", SaveMetadataV2.Create("slot_0"), delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(2), new ProtobufBlobSerializer(), 1);
                    });
                });

                string slotPath = store.GetSlotPath("slot_0");
                Assert.IsTrue(store.HasBackup("slot_0"));
                Assert.IsTrue(store.DeleteSlot("slot_0", true));
                Assert.IsFalse(Directory.Exists(slotPath));
                Assert.IsFalse(store.HasBackup("slot_0"));
            }
        }

        [Test]
        public void SaveSlot_PathTraversal_IsRejected()
        {
            string root = Path.Combine(_root, "Slots");
            using (SaveSlotStore store = new SaveSlotStore(root))
            {
                Assert.Throws<ArgumentException>(delegate
                {
                    store.GetFilePath("../outside", "core.sav");
                });

                Assert.Throws<ArgumentException>(delegate
                {
                    store.SaveSlot("../outside", SaveMetadataV2.Create("x"), delegate(SaveSlotBuilder builder)
                    {
                    });
                });

                Assert.Throws<ArgumentException>(delegate
                {
                    store.GetFilePath("slot_0", "../outside.sav");
                });
            }
        }

        [Test]
        public void ValidateSlot_DetectsFileCorruption()
        {
            string root = Path.Combine(_root, "Slots");
            using (SaveSlotStore store = new SaveSlotStore(root))
            {
                store.SaveSlot("slot_0", SaveMetadataV2.Create("slot_0"), delegate(SaveSlotBuilder builder)
                {
                    builder.WriteContainer("core.sav", delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(1, CreatePayload(1), new ProtobufBlobSerializer(), 1);
                    });
                });

                string filePath = store.GetFilePath("slot_0", "core.sav");
                using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    int value = stream.ReadByte();
                    stream.Position = 0;
                    stream.WriteByte((byte)(value ^ 0xFF));
                }

                string error;
                Assert.IsFalse(store.ValidateSlot("slot_0", out error));
                Assert.IsNotEmpty(error);
            }
        }

        private static SlotTestPayload CreatePayload(int id)
        {
            SlotTestPayload payload = new SlotTestPayload();
            payload.Id = id;
            payload.Name = "slot-" + id;
            return payload;
        }

        [ProtoContract]
        public class SlotTestPayload
        {
            [ProtoMember(1)]
            public int Id;

            [ProtoMember(2)]
            public string Name;
        }
    }
}
