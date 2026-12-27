/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;
using NUnit.Framework;
using SuperPutty.Data;
using SuperPutty.Scp;
using SuperPutty.Utils;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class SecurityAndMigrationTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyProTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
            catch
            {
            }
        }

        [Test]
        public void SafeXml_RejectsDtdAndExternalEntities()
        {
            const string maliciousXml =
                "<?xml version=\"1.0\"?>" +
                "<!DOCTYPE foo [ <!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\"> ]>" +
                "<ArrayOfSessionData><SessionData SessionId=\"&xxe;\" /></ArrayOfSessionData>";

            Assert.Throws<XmlException>(() => SafeXml.LoadDocumentFromXml(maliciousXml));

            string xmlPath = Path.Combine(tempDir, "xxe.xml");
            File.WriteAllText(xmlPath, maliciousXml);

            Assert.Throws<XmlException>(() => SafeXml.LoadDocument(xmlPath));
            var ex = Assert.Throws<InvalidOperationException>(() => SessionData.LoadSessionsFromFile(xmlPath));
            Assert.IsInstanceOf<XmlException>(ex.InnerException);

            using (var sr = new StringReader(maliciousXml))
            using (XmlReader reader = SafeXml.CreateReader(sr))
            {
                Assert.Throws<XmlException>(() =>
                {
                    while (reader.Read()) { }
                });
            }
        }

        [Test]
        public void SensitiveDataRedactor_RedactsCliFlagsUrlsAndKeyValues()
        {
            string input = "-ssh -P 22 -pw superSecret! -l alice host.example.com";
            string redacted = SensitiveDataRedactor.Redact(input);
            Assert.IsFalse(redacted.Contains("superSecret!"));
            StringAssert.Contains(SensitiveDataRedactor.RedactedValue, redacted);

            string url = "sftp://alice:MyPass99@files.example.com:22/home/alice";
            string redactedUrl = SensitiveDataRedactor.Redact(url);
            Assert.IsFalse(redactedUrl.Contains("MyPass99"));
            StringAssert.Contains("alice:" + SensitiveDataRedactor.RedactedValue + "@files.example.com", redactedUrl);

            string kv = "password=topsecret;token=abc123;passphrase=\"my phrase\"";
            string redactedKv = SensitiveDataRedactor.Redact(kv);
            Assert.IsFalse(redactedKv.Contains("topsecret"));
            Assert.IsFalse(redactedKv.Contains("abc123"));
            Assert.IsFalse(redactedKv.Contains("my phrase"));

            string argsRedacted = SensitiveDataRedactor.RedactArgs(new[] { "-ssh", "-pw", "HiddenPw", "--password", "OtherPw", "host1" });
            Assert.IsFalse(argsRedacted.Contains("HiddenPw"));
            Assert.IsFalse(argsRedacted.Contains("OtherPw"));
            StringAssert.Contains("host1", argsRedacted);
        }

        [Test]
        public void SensitiveDataRedactor_ClassifiesSettingNames()
        {
            Assert.IsTrue(SensitiveDataRedactor.IsSensitiveSettingName("Password"));
            Assert.IsTrue(SensitiveDataRedactor.IsSensitiveSettingName("SshPassphrase"));
            Assert.IsTrue(SensitiveDataRedactor.IsSensitiveSettingName("ApiToken"));
            Assert.IsTrue(SensitiveDataRedactor.IsSensitiveSettingName("CommandBarHistory"));
            Assert.IsFalse(SensitiveDataRedactor.IsSensitiveSettingName("PuttyExe"));
            Assert.IsFalse(SensitiveDataRedactor.IsSensitiveSettingName("WindowPosition"));
        }

        [Test]
        public void CommandLineOptions_IgnoresPasswordFlagAndOmitsFromUsage()
        {
            var opts = new CommandLineOptions(new[] { "-ssh", "-P", "2222", "-l", "alice", "-pw", "NeverStoreMe", "example.com" });
            Assert.IsTrue(opts.IsValid);
            Assert.AreEqual(ConnectionProtocol.SSH, opts.Protocol);
            Assert.AreEqual(2222, opts.Port);
            Assert.AreEqual("alice", opts.UserName);
            Assert.AreEqual("example.com", opts.Host);
            Assert.IsNull(opts.Password);

            string usage = CommandLineOptions.Usage();
            Assert.IsFalse(usage.Contains("-pw PASSWORD"));
        }

        [Test]
        public void PuttyStartInfo_NeverEmitsPasswordCliFlag()
        {
            bool orig = PuttyStartInfo.AllowPlainTextPasswordArg;
            try
            {
                PuttyStartInfo.AllowPlainTextPasswordArg = false;
                var session = new SessionData
                {
                    SessionId = "Test/Server1",
                    SessionName = "Server1",
                    Host = "example.com",
                    Port = 22,
                    Proto = ConnectionProtocol.SSH,
                    Username = "alice",
                    Password = "PlainTextPassword",
                    ExtraArgs = "-pw InlineSecret -v"
                };

                var startInfo = new PuttyStartInfo(session);
                Assert.IsFalse(startInfo.Args.Contains("-pw"));
                Assert.IsFalse(startInfo.Args.Contains("PlainTextPassword"));
                Assert.IsFalse(startInfo.Args.Contains("InlineSecret"));
                StringAssert.Contains("-v", startInfo.Args);
            }
            finally
            {
                PuttyStartInfo.AllowPlainTextPasswordArg = orig;
            }
        }

        [Test]
        public void PuttyStartInfo_RespectsOptInAllowPlainTextPuttyPasswordArg()
        {
            bool orig = PuttyStartInfo.AllowPlainTextPasswordArg;
            try
            {
                PuttyStartInfo.AllowPlainTextPasswordArg = true;
                var session = new SessionData
                {
                    SessionId = "Test/Server2",
                    SessionName = "Server2",
                    Host = "example.com",
                    Port = 22,
                    Proto = ConnectionProtocol.SSH,
                    Username = "alice",
                    ExtraArgs = "-pw InlineSecret -v"
                };

                var startInfo = new PuttyStartInfo(session);
                StringAssert.Contains("-pw InlineSecret", startInfo.Args);
                StringAssert.Contains("-v", startInfo.Args);
            }
            finally
            {
                PuttyStartInfo.AllowPlainTextPasswordArg = orig;
            }
        }

        [Test]
        public void PscpClient_ToArgs_NeverEmitsPasswordCliFlag()
        {
            var session = new SessionData
            {
                SessionId = "Test/Scp1",
                SessionName = "Scp1",
                Host = "example.com",
                Port = 22,
                Proto = ConnectionProtocol.SSH,
                Username = "alice",
                Password = "ScpSecretPassword",
                ExtraArgs = "-pw ExtraSecret -C"
            };

            string args = PscpClient.ToArgs(session, "ExplicitSecret", "/tmp");
            Assert.IsFalse(args.Contains("-pw"));
            Assert.IsFalse(args.Contains("ExplicitSecret"));
            Assert.IsFalse(args.Contains("ExtraSecret"));
            StringAssert.Contains("-C", args);
        }

        [Test]
        public void SessionData_LegacyXmlRoundTrip_PreservesSessions()
        {
            string xmlPath = Path.Combine(tempDir, "Sessions.XML");
            var original = new List<SessionData>
            {
                new SessionData
                {
                    SessionId = "Prod/App01",
                    SessionName = "App01",
                    Host = "app01.internal",
                    Port = 22,
                    Proto = ConnectionProtocol.SSH,
                    Username = "deploy",
                    PuttySession = "Default Settings",
                    Note = "Primary app host"
                }
            };

            SessionData.SaveSessionsToFile(original, xmlPath);
            List<SessionData> loaded = SessionData.LoadSessionsFromFile(xmlPath);

            Assert.AreEqual(1, loaded.Count);
            Assert.AreEqual("Prod/App01", loaded[0].SessionId);
            Assert.AreEqual("app01.internal", loaded[0].Host);
            Assert.AreEqual(22, loaded[0].Port);
            Assert.AreEqual(ConnectionProtocol.SSH, loaded[0].Proto);
            Assert.AreEqual("deploy", loaded[0].Username);
            Assert.AreEqual("Primary app host", loaded[0].Note);
        }

        [Test]
        public void SingleInstanceHelper_NamedPipeRoundTrip_DeliversArguments()
        {
            string pipeName = SingleInstanceHelper.BuildPerUserPipeName("SuperPuttyPro.Test." + Guid.NewGuid().ToString("N"));
            string[] received = null;
            using (var done = new ManualResetEventSlim(false))
            using (var server = new SingleInstanceHelper(pipeName, args =>
            {
                received = args;
                done.Set();
            }))
            {
                server.Start();
                Thread.Sleep(150);

                var expected = new[] { "-session", "Prod/App01" };
                SingleInstanceHelper.SendArgs(pipeName, expected, 3000);

                Assert.IsTrue(done.Wait(3000), "Named pipe server did not receive arguments in time.");
                Assert.AreEqual(expected, received);
            }
        }
    }
}
