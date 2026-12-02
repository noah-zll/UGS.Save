//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using ProtoBuf;

namespace UGS.Save.Tests
{
    /// <summary>
    /// 容器、原子写、压缩、加密与迁移测试。
    /// </summary>
    public class SaveContainerTests
    {
        private string _root;

        [SetUp]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "UGS.Save.Tests", Guid.NewGuid().ToString("N"));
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
        public void ProtobufEntry_RoundTrip()
        {
            string path = Path.Combine(_root, "protobuf.sav");
            TestPayload payload = CreatePayload(42, "protobuf");

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, payload, new ProtobufBlobSerializer(), 3, "payload");
            });

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                SaveEntryHeader header = reader.GetEntry(1);
                Assert.AreEqual(SaveCodec.Protobuf, header.Codec);
                Assert.AreEqual(3, header.SchemaVersion);

                TestPayload loaded = reader.Read<TestPayload>(1, new ProtobufBlobSerializer());
                Assert.AreEqual(payload.Id, loaded.Id);
                Assert.AreEqual(payload.Name, loaded.Name);
                Assert.AreEqual(payload.Values.Count, loaded.Values.Count);
            }
        }

        [Test]
        public void JsonEntry_RoundTrip()
        {
            string path = Path.Combine(_root, "json.sav");
            TestPayload payload = CreatePayload(7, "json");

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(2, payload, new JsonBlobSerializer(), 1, "payload");
            });

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                TestPayload loaded = reader.Read<TestPayload>(2, new JsonBlobSerializer());
                Assert.AreEqual(payload.Id, loaded.Id);
                Assert.AreEqual(payload.Name, loaded.Name);
            }
        }

        [Test]
        public void RawEntry_RoundTrip()
        {
            string path = Path.Combine(_root, "raw.sav");
            byte[] payload = Encoding.UTF8.GetBytes("raw-bytes");

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntryRaw(3, payload, SaveCodec.Raw, 1, "raw");
            });

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                byte[] loaded = reader.ReadRawBytes(3);
                CollectionAssert.AreEqual(payload, loaded);
            }
        }

        [Test]
        public void MultipleEntries_ReadIndependently()
        {
            string path = Path.Combine(_root, "multi.sav");

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, CreatePayload(1, "one"), new ProtobufBlobSerializer(), 1);
                writer.AddEntry(2, CreatePayload(2, "two"), new ProtobufBlobSerializer(), 1);
            });

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                Assert.AreEqual(2, reader.Entries.Count);
                Assert.AreEqual(1, reader.Read<TestPayload>(1, new ProtobufBlobSerializer()).Id);
                Assert.AreEqual(2, reader.Read<TestPayload>(2, new ProtobufBlobSerializer()).Id);
            }
        }

        [Test]
        public void Compression_ReducesLargePayload()
        {
            string path = Path.Combine(_root, "compressed.sav");
            string text = new string('A', 100000);
            TestPayload payload = new TestPayload();
            payload.Id = 1;
            payload.Name = text;
            payload.Values = new List<int>();

            SaveContainerOptions options = new SaveContainerOptions();
            options.CompressByDefault = true;
            options.CompressionThresholdBytes = 1;

            SaveStorage.SaveContainer(path, options, delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, payload, new ProtobufBlobSerializer(), 1);
            });

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                SaveEntryHeader header = reader.GetEntry(1);
                Assert.IsTrue(header.IsCompressed);
                Assert.Less(header.StoredLength, header.RawLength);

                TestPayload loaded = reader.Read<TestPayload>(1, new ProtobufBlobSerializer());
                Assert.AreEqual(text, loaded.Name);
            }
        }

        [Test]
        public void Encryption_RoundTrip_AndWrongKeyFails()
        {
            string path = Path.Combine(_root, "encrypted.sav");
            TestPayload payload = CreatePayload(9, "encrypted");

            SaveContainerOptions writeOptions = new SaveContainerOptions();
            writeOptions.Encrypt = true;
            writeOptions.EncryptionKey = "correct-key";

            SaveStorage.SaveContainer(path, writeOptions, delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, payload, new ProtobufBlobSerializer(), 1);
            });

            SaveContainerOptions readOptions = new SaveContainerOptions();
            readOptions.EncryptionKey = "correct-key";

            using (SaveContainerReader reader = SaveContainerReader.Open(path, readOptions))
            {
                Assert.IsTrue(reader.GetEntry(1).IsEncrypted);
                Assert.AreEqual("encrypted", reader.Read<TestPayload>(1, new ProtobufBlobSerializer()).Name);
            }

            SaveContainerOptions wrongOptions = new SaveContainerOptions();
            wrongOptions.EncryptionKey = "wrong-key";

            using (SaveContainerReader reader = SaveContainerReader.Open(path, wrongOptions))
            {
                Assert.Throws<SaveContainerException>(delegate
                {
                    reader.ReadRawBytes(1);
                });
            }
        }

        [Test]
        public void Corruption_IsDetected()
        {
            string path = Path.Combine(_root, "corrupt.sav");
            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, CreatePayload(1, "corrupt"), new ProtobufBlobSerializer(), 1);
            });

            long payloadOffset;
            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                payloadOffset = reader.GetEntry(1).Offset;
            }

            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                stream.Position = payloadOffset;
                int value = stream.ReadByte();
                stream.Position = payloadOffset;
                stream.WriteByte((byte)(value ^ 0xFF));
            }

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                Assert.Throws<SaveContainerException>(delegate
                {
                    reader.ReadRawBytes(1);
                });
            }
        }

        [Test]
        public void InvalidMagic_IsRejected()
        {
            string path = Path.Combine(_root, "invalid.sav");
            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

            Assert.Throws<SaveContainerException>(delegate
            {
                SaveContainerReader.Open(path);
            });
        }

        [Test]
        public void AtomicWrite_KeepsBackup_AndRestores()
        {
            string path = Path.Combine(_root, "atomic.sav");

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, CreatePayload(1, "v1"), new ProtobufBlobSerializer(), 1);
            });

            SaveStorage.SaveContainer(path, new SaveContainerOptions(), delegate(SaveContainerWriter writer)
            {
                writer.AddEntry(1, CreatePayload(2, "v2"), new ProtobufBlobSerializer(), 1);
            });

            Assert.IsTrue(SaveStorage.HasBackup(path));

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                Assert.AreEqual(2, reader.Read<TestPayload>(1, new ProtobufBlobSerializer()).Id);
            }

            Assert.IsTrue(SaveStorage.RestoreBackup(path));

            using (SaveContainerReader reader = SaveContainerReader.Open(path))
            {
                Assert.AreEqual(1, reader.Read<TestPayload>(1, new ProtobufBlobSerializer()).Id);
            }
        }

        [Test]
        public void Migration_ChainsFromV1ToV3()
        {
            SaveMigrationRegistry registry = new SaveMigrationRegistry();
            registry.Register(1, 1, 2, delegate(byte[] payload)
            {
                return AppendByte(payload, 2);
            });
            registry.Register(1, 2, 3, delegate(byte[] payload)
            {
                return AppendByte(payload, 3);
            });

            byte[] result;
            int version;
            bool migrated = registry.TryMigrate(1, 1, 3, new byte[] { 1 }, out result, out version);

            Assert.IsTrue(migrated);
            Assert.AreEqual(3, version);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result);
        }

        [Test]
        public void Migration_MissingStep_ReturnsFalse()
        {
            SaveMigrationRegistry registry = new SaveMigrationRegistry();
            registry.Register(1, 1, 2, delegate(byte[] payload) { return payload; });

            byte[] result;
            int version;
            bool migrated = registry.TryMigrate(1, 1, 3, new byte[] { 1 }, out result, out version);

            Assert.IsFalse(migrated);
        }

        [Test]
        public void Session_SaveAndLoad()
        {
            using (SaveSession session = new SaveSession(_root))
            {
                SaveOperationResult saveResult = session.SaveContainer("slot_0", "core.sav",
                    delegate(SaveContainerWriter writer)
                    {
                        writer.AddEntry(10, CreatePayload(10, "session"), new ProtobufBlobSerializer(), 2);
                    });

                Assert.IsTrue(saveResult.Success, saveResult.Error != null ? saveResult.Error.Message : string.Empty);
                Assert.IsTrue(session.Exists("slot_0", "core.sav"));

                TestPayload loaded = session.LoadEntry<TestPayload>(
                    "slot_0", "core.sav", 10, new ProtobufBlobSerializer());

                Assert.AreEqual(10, loaded.Id);
                Assert.AreEqual("session", loaded.Name);
            }
        }

        [Test]
        public void Session_PathTraversal_IsRejected()
        {
            using (SaveSession session = new SaveSession(_root))
            {
                Assert.Throws<ArgumentException>(delegate
                {
                    session.GetFilePath("../outside", "core.sav");
                });

                Assert.Throws<ArgumentException>(delegate
                {
                    session.GetFilePath("slot_0", "../outside.sav");
                });
            }
        }

        private static TestPayload CreatePayload(int id, string name)
        {
            TestPayload payload = new TestPayload();
            payload.Id = id;
            payload.Name = name;
            payload.Values = new List<int>();
            payload.Values.Add(id);
            payload.Values.Add(id + 1);
            return payload;
        }

        private static byte[] AppendByte(byte[] source, byte value)
        {
            byte[] result = new byte[source.Length + 1];
            Buffer.BlockCopy(source, 0, result, 0, source.Length);
            result[result.Length - 1] = value;
            return result;
        }

        [ProtoContract]
        public class TestPayload
        {
            [ProtoMember(1)]
            public int Id;

            [ProtoMember(2)]
            public string Name;

            [ProtoMember(3)]
            public List<int> Values;
        }
    }
}
