using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Транзакции режимов, миграция и обязательные положения
    /// </summary>
    [TestFixture]
    public sealed class RepositoryStateTests
    {
        /// <summary>
        /// 
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _path = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private ModelDataRepository _repository = null!;

        /// <summary>
        /// 
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vrdo_state_" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _path = Path.Combine(_root, "VrdoPdg.db");
            File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory,
                "TestData", "VrdoPdg.db"), _path);
            _repository = new ModelDataRepository(_path);
        }

        /// <summary>
        /// 
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void SaveRegime_PreservesMandatoryHoursAndNullableValues()
        {
            Assert.That(Scalar("SELECT COUNT(*) " +
                "FROM pragma_table_info('Device_mode') " +
                "WHERE name='p_gen'"), Is.Zero);

            ModeSchema(false);
            var devices = _repository.GetDevices();
            var controlled = devices.First(d => d.Type == DeviceType.Controlled);
            var switched = devices.First(d => d.Type == DeviceType.Switched);
            _repository.SaveMandatoryPositions(new Dictionary<int,
                MandatoryPosition> { [controlled.Id] = MandatoryPosition.On,
                    [switched.Id] = MandatoryPosition.Off });
            var point = _repository.GetControlPoints().First(p =>
                p.MainNode != null);

            _repository.SaveRegime(new[] { new NodeVoltage(
                point.MainNode!.Number, 1, 512.5) }, new[]
                {
                    new DeviceMode(controlled.Id, 1, true, 10, -100, 100,
                        515, true),
                    new DeviceMode(switched.Id, 1, false, null, null, null,
                        null, false)
                });

            var positions = _repository.GetMandatoryPositions();

            Assert.That(positions[controlled.Id], Is.EqualTo(MandatoryPosition.On));
            Assert.That(positions[switched.Id], Is.EqualTo(MandatoryPosition.Off));
            Assert.That(Scalar("SELECT COUNT(*) FROM Device_mode"),
                Is.EqualTo(48));
            Assert.That(Scalar("SELECT COUNT(*) FROM Node_voltage"),
                Is.EqualTo(1));
            Assert.That(Scalar("SELECT COUNT(*) FROM Device_mode " +
                "WHERE hour=1 AND q_dev IS NULL"), Is.EqualTo(1));
            Assert.That(Scalar("SELECT COUNT(*) FROM Device_mode " +
                "WHERE hour=1 AND is_fixed=1"), Is.EqualTo(1));
            Assert.That(Scalar("SELECT COUNT(*) FROM Device_mode " +
                "WHERE hour=1 AND is_on=1 AND q_dev=10 AND q_min=-100 " +
                "AND q_max=100 AND u_set=515 AND is_fixed=1"), Is.EqualTo(1));
            _repository.SaveRegime(Array.Empty<NodeVoltage>(),
                Array.Empty<DeviceMode>());
            Assert.That(_repository.GetMandatoryPositions(),
                Has.Count.EqualTo(2));
            Assert.That(Scalar("SELECT COUNT(*) FROM Node_voltage"), Is.Zero);
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Mandatory_InvalidInputRollsBackPreviousPositions()
        {
            ModeSchema(false);
            var controlled = _repository.GetDevices().First(d =>
                d.Type == DeviceType.Controlled);
            var original = new Dictionary<int, MandatoryPosition>
                { [controlled.Id] = MandatoryPosition.On };

            _repository.SaveMandatoryPositions(original);

            Assert.Throws<ArgumentNullException>(() =>
                _repository.SaveMandatoryPositions(null!));

            Assert.Throws<ArgumentException>(() =>
                _repository.SaveMandatoryPositions(new Dictionary<int,
                    MandatoryPosition> { [controlled.Id] = (MandatoryPosition)99 }));

            foreach (int id in new[] { int.MaxValue, _repository.GetDevices()
                .First(d => d.Type == DeviceType.Generator).Id })
            {
                Assert.Throws<VrdoException>(() =>
                    _repository.SaveMandatoryPositions(new Dictionary<int,
                        MandatoryPosition> { [id] = MandatoryPosition.On }));
            }
            Assert.That(_repository.GetMandatoryPositions(), Is.EqualTo(original));
            _repository.SaveMandatoryPositions(
                new Dictionary<int, MandatoryPosition> { [controlled.Id] =
                    MandatoryPosition.Unspecified });
            Assert.That(_repository.GetMandatoryPositions(), Is.Empty);
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Mandatory_InconsistentHoursAreRejected()
        {
            ModeSchema(true);
            var device = _repository.GetDevices().First(d =>
                d.Type == DeviceType.Controlled);

            _repository.SaveMandatoryPositions(new Dictionary<int,
                MandatoryPosition> { [device.Id] = MandatoryPosition.On });

            Execute("UPDATE Device_mode SET position_dev=1 WHERE hour=1");
            Assert.Throws<VrdoException>(() =>
                _repository.GetMandatoryPositions());
            Execute("UPDATE Device_mode SET position_dev=9");
            Assert.Throws<VrdoException>(() =>
                _repository.GetMandatoryPositions());
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void SaveMainNode_ValidatesOwnershipAndNoOp()
        {
            var original = _repository.GetControlPoints().First();
            Execute("INSERT INTO Control_point(id_cp,id_ps,name_cp) " +
                "VALUES(2147483646," + original.PowerSystemId + "," +
                "'Другой объект'); INSERT INTO Node(id_node,id_cp,is_main) " +
                "VALUES(2147483646,2147483646,1);");

            var points = _repository.GetControlPoints().Where(p =>
                p.MainNode != null).Take(2).ToArray();
            bool callback = false;

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _repository.SaveMainNode(points[0].Id, 0, (_, _) => { }));

            Assert.Throws<VrdoException>(() => _repository.SaveMainNode(
                int.MaxValue, 123, (_, _) => { }));

            Assert.Throws<VrdoException>(() => _repository.SaveMainNode(
                points[0].Id, points[1].MainNode!.Number, (_, _) => { }));

            var result = _repository.SaveMainNode(points[0].Id,
                points[0].MainNode!.Number, (_, _) => callback = true);

            Assert.That(callback, Is.False);
            Assert.That(result.MainNode!.Number,
                Is.EqualTo(points[0].MainNode!.Number));

            int number = Enumerable.Range(900000, 10000).First(n =>
                _repository.GetControlPoints().All(p => p.Nodes.All(x =>
                    x.Number != n)));

            result = _repository.SaveMainNode(points[0].Id, number,
                (_, after) => callback = after.MainNode!.Number == number);

            Assert.That(callback, Is.True);
            Assert.That(result.MainNode!.Number, Is.EqualTo(number));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void SaveRegime_SqlFailureRollsBackDeletedRows()
        {
            ModeSchema(true);
            var point = _repository.GetControlPoints().First(
                p => p.MainNode != null);

            _repository.SaveRegime(new[] { new NodeVoltage(
                point.MainNode!.Number, 1, 510) }, Array.Empty<DeviceMode>());

            Execute("CREATE TRIGGER reject_voltage BEFORE INSERT ON " +
                "Node_voltage BEGIN SELECT RAISE(ABORT,'test failure'); END;");
            Assert.Throws<SqliteException>(() => _repository.SaveRegime(
                new[] { new NodeVoltage(point.MainNode.Number, 2, 520) },
                Array.Empty<DeviceMode>()));
            Assert.That(Scalar("SELECT COUNT(*) FROM Node_voltage WHERE " +
                "hour=1 AND u_node=510"), Is.EqualTo(1));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="dated"></param>
        [TestCase(false)]
        [TestCase(true)]
        public void Schedule_PreservesOptionalScheduleDate(bool dated)
        {
            var cp = _repository.GetControlPoints().First();
            var received = new DateTime(2026, 12, 17, 12, 30, 0);
            _repository.SaveVoltageSchedule(new[]
            {
                new VoltageBounds(cp.Id, 1, 500, 525, received,
                    dated ? received.Date : null)
            });
            var saved = _repository.GetVoltageSchedule().Single(item =>
                item.ControlPointId == cp.Id && item.Hour == 1);
            Assert.That(saved.ScheduleDate, Is.EqualTo(
                dated ? received.Date : (DateTime?)null));
            Assert.That(saved.ReceivedAt, Is.EqualTo(received));
            Assert.That(saved.LowerBound, Is.EqualTo(500));
            Assert.That(saved.UpperBound, Is.EqualTo(525));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void SaveMainNode_PointWithoutMainNodeCanSelectExistingSecondary()
        {
            var cp = _repository.GetControlPoints().First();
            Execute("UPDATE Node SET is_main=0 WHERE id_cp=" + cp.Id);
            int node = _repository.GetControlPoints().Single(
                p => p.Id == cp.Id).Nodes.First().Number;
            bool savedLayout = false;
            var after = _repository.SaveMainNode(cp.Id, node, (before, updated) =>
            {
                Assert.That(before.MainNode, Is.Null);
                Assert.That(updated.MainNode!.Number, Is.EqualTo(node));
                savedLayout = true;
            });
            Assert.That(savedLayout, Is.True);
            Assert.That(after.MainNode!.Number, Is.EqualTo(node));
            Assert.That(_repository.GetControlPoints().Single(
                p => p.Id == cp.Id).MainNode!.Number, Is.EqualTo(node));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="position"></param>
        private void ModeSchema(bool position)
        {
            Execute("DROP TABLE Device_mode; CREATE TABLE Device_mode (" +
                "id_dev INTEGER NOT NULL REFERENCES Device(id_dev)," +
                "hour INTEGER NOT NULL,is_on INTEGER NOT NULL," +
                "q_dev REAL,q_min REAL,q_max REAL,u_set REAL," +
                "is_fixed INTEGER NOT NULL" +
                (position ? ",position_dev INTEGER NOT NULL DEFAULT 2" : "") +
                ",PRIMARY KEY(id_dev,hour));");
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="sql"></param>
        private void Execute(string sql)
        {
            using var connection = new SqliteConnection("Data Source=" + _path);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="sql"></param>
        /// <returns></returns>
        private long Scalar(string sql)
        {
            using var connection = new SqliteConnection("Data Source=" + _path);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;

            return Convert.ToInt64(command.ExecuteScalar());
        }
    }
}
