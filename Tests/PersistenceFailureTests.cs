using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.SmpSmzu;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Отказы замены файла и сохранение причины отказа отката
    /// </summary>
    [TestFixture]
    public sealed class PersistenceFailureTests
    {
        /// <summary>
        /// 
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vrdo_persist_" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        /// <summary>
        /// 
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// Validate разрешает существующий writer, следующий StreamReader
        /// с FileShare.Read отклоняет его. Это семантика разделения Windows.
        /// </summary>
        [Test]
        [Platform("Win")]
        public void SourceDate_SharingConflictIsReportedAsAccessDenied()
        {
            string date = Path.Combine(_root, "date.txt");
            File.WriteAllText(date, "171226");

            using var writer = new FileStream(date, FileMode.Open,
                FileAccess.Write, FileShare.Read);

            var error = Assert.Throws<DataFileException>(() =>
                SourceFileValidator.GetSmpVzdPath(_root, date))!;

            Assert.That(error.Error, Is.EqualTo(DataFileError.AccessDenied));
            Assert.That(error.InnerException, Is.InstanceOf<IOException>());
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="csv"></param>
        [TestCase(true)]
        [TestCase(false)]
        public void AtomicSave_FailedReplacementRemovesTemporaryFile(bool csv)
        {
            string directory = Path.Combine(_root, "destination.csv");
            Directory.CreateDirectory(directory);

            var source = new SmpSmzuDocument(Array.Empty<string>(),
                Array.Empty<SmpSmzuRecord>(), "\n", new UTF8Encoding(false), null);

            var method = csv
                ? typeof(SmpVzdCsvWriter).GetMethod("SaveFile",
                    BindingFlags.Static | BindingFlags.NonPublic)!
                : typeof(DataLoadService).GetMethod("SaveSmpVzd",
                    BindingFlags.Static | BindingFlags.NonPublic)!;

            object[] args = csv
                ? new object[] { directory, "new", source }
                : new object[] { directory, "new", source.Encoding };

            var error = Assert.Throws<TargetInvocationException>(() =>
                method.Invoke(null, args))!;

            Assert.That(error.InnerException,
                Is.InstanceOf<IOException>().Or
                    .InstanceOf<UnauthorizedAccessException>());
            Assert.That(Directory.GetFiles(_root, "*.tmp"), Is.Empty);
            Assert.That(Directory.Exists(directory), Is.True);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="node"></param>
        /// <param name="hour"></param>
        /// <param name="voltage"></param>
        [TestCase(0, 1, 510d)]
        [TestCase(6000, 0, 510d)]
        [TestCase(6000, 25, 510d)]
        [TestCase(6000, 1, 0d)]
        [TestCase(6000, 1, double.NaN)]
        public void Csv_InvalidWriteArgumentsAreRejected(
            int node, int hour, double voltage)
        {
            var document = new SmpSmzuDocument(Array.Empty<string>(),
                Array.Empty<SmpSmzuRecord>(), "\n", Encoding.UTF8, null);
            var writer = new SmpVzdCsvWriter();

            Assert.Throws<DataFileException>(() => writer.WriteVoltage(
                Path.Combine(_root, "missing.csv"),
                document, node, hour, voltage));
            Assert.Throws<DataFileException>(() => writer.WriteVoltage(
                "", document, 6000, 1, 510));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Csv_FractionalPriorityIsRejected()
        {
            string path = Path.Combine(_root, "priority.csv");
            File.WriteAllText(path, "01;1;24;6000;0;0;510;0;0;1.5\n");

            Assert.Throws<DataFileException>(() =>
                new SmpSmzuCsvReader().Read(path));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Layout_LostFileHandleReportsOriginalAndRestoreFailure()
        {
            string path = Path.Combine(_root, "layout.json");

            File.WriteAllText(path, """
                {
                    "lowerVoltageBound":500,
                    "upperVoltageBound":525,
                    "powerSystems":[
                    {
                        "name":"Система",
                        "blocks":[
                        {
                            "controlPoints":[
                            {
                                "name":"КП",
                                "groups":[
                                {
                                    "caption":"U сш",
                                    "columns":[
                                    {
                                        "kind":"BusVoltage",
                                        "number":564
                                    }]
                                }]
                            }]
                        }]
                    }]
                }
                """);

            var storage = new HourlyLayoutStorage(path);
            var before = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) });
            var after = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(565, true) });
            var cause = new IOException("commit failed");
            var error = Assert.Throws<VrdoException>(() =>
                storage.UpdateMainNode(new Dictionary<int, string>
                {
                    [1] = "Система"
                }, save =>
                {
                    save(before, after);
                    var stream = save.Target!.GetType().GetFields(
                        BindingFlags.Instance | BindingFlags.Public |
                        BindingFlags.NonPublic).Select(field =>
                            field.GetValue(save.Target))
                                .OfType<FileStream>().Single();
                    stream.Dispose();
                    throw cause;
                }, json => HourlyLayout.Parse(json)))!;

            Assert.That(error.InnerException, Is.SameAs(cause));
            Assert.That(error.Message, Does.Contain("восстановить"));
            Assert.That(error.Details, Does.Contain("commit failed"));
        }
    }
}
