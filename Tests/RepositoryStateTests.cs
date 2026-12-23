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
        /// Изолированный временный каталог файлов текущего теста
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// Полный путь к файлу, изменяемому только в пределах текущего теста
        /// </summary>
        private string _path = string.Empty;

        /// <summary>
        /// Репозиторий временной копии тестовой базы данных
        /// </summary>
        private ModelDataRepository _repository = null!;

        /// <summary>
        /// Создает изолированные файлы и исходные данные для одного теста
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
        /// Освобождает ресурсы и удаляет временные файлы текущего теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// Проверяет сохранение режима без активной мощности, с
        /// nullable-полями и сохранением обязательных часов
        /// </summary>
        [Test]
        public void SaveRegime_PreservesMandatoryHoursAndNullableValues()
        {
            Assert.That(Scalar("SELECT COUNT(*) " +
                "FROM pragma_table_info('Device_mode') " +
                "WHERE name='p_gen'"), Is.Zero);

            ModeSchema(false);
            var devices = _repository.GetDevices();
            var controlled = devices.First(
                d => d.Type == DeviceType.Controlled);
            var switched = devices.First(d => d.Type == DeviceType.Switched);
            _repository.SaveMandatoryPositions(new Dictionary<int,
                MandatoryPosition> { [controlled.Id] = MandatoryPosition.On,
                    [switched.Id] = MandatoryPosition.Off });
            var point = _repository.GetControlPoints().First(p =>
                p.MainNode != null);

            _repository.SaveRegime([ new NodeVoltage(
                point.MainNode!.Number, 1, 512.5) ],
                [
                    new DeviceMode(
                        controlled.Id, 1, true, 10, -100, 100, 515, true),
                    new DeviceMode(
                        switched.Id, 1, false, null, null, null, null, false)
                ]);

            var positions = _repository.GetMandatoryPositions();

            Assert.That(positions[controlled.Id],
                Is.EqualTo(MandatoryPosition.On));
            Assert.That(positions[switched.Id],
                Is.EqualTo(MandatoryPosition.Off));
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
            _repository.SaveRegime([],
                []);
            Assert.That(_repository.GetMandatoryPositions(),
                Has.Count.EqualTo(2));
            Assert.That(Scalar("SELECT COUNT(*) FROM Node_voltage"), Is.Zero);
        }

        /// <summary>
        /// Проверяет сохранение прежних положений после отказа
        /// валидации новых данных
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
                    MandatoryPosition>
                {
                    [controlled.Id] = (MandatoryPosition)99
                }));

            foreach (int id in new[] { int.MaxValue, _repository.GetDevices()
                .First(d => d.Type == DeviceType.Generator).Id })
            {
                Assert.Throws<VrdoException>(() =>
                    _repository.SaveMandatoryPositions(new Dictionary<int,
                        MandatoryPosition> { [id] = MandatoryPosition.On }));
            }
            Assert.That(_repository.GetMandatoryPositions(),
                Is.EqualTo(original));
            _repository.SaveMandatoryPositions(
                new Dictionary<int, MandatoryPosition> { [controlled.Id] =
                    MandatoryPosition.Unspecified });
            Assert.That(_repository.GetMandatoryPositions(), Is.Empty);
        }

        /// <summary>
        /// Проверяет отклонение недопустимых или противоречащих друг
        /// другу почасовых положений БД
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
        /// Проверяет принадлежность узла КП, изменение основного узла и
        /// отсутствие записи при выборе прежнего узла
        /// </summary>
        [Test]
        public void SaveMainNode_ValidatesOwnershipAndNoOp()
        {
            var original = _repository.GetControlPoints()[0];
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
        /// Проверяет восстановление удаленных строк режима при SQL-ошибке
        /// вставки новых данных
        /// </summary>
        [Test]
        public void SaveRegime_SqlFailureRollsBackDeletedRows()
        {
            ModeSchema(true);
            var point = _repository.GetControlPoints().First(
                p => p.MainNode != null);

            _repository.SaveRegime([ new NodeVoltage(
                point.MainNode!.Number, 1, 510) ], []);

            Execute("CREATE TRIGGER reject_voltage BEFORE INSERT ON " +
                "Node_voltage BEGIN SELECT RAISE(ABORT,'test failure'); END;");
            Assert.Throws<SqliteException>(() => _repository.SaveRegime(
                [new NodeVoltage(point.MainNode.Number, 2, 520)],
                []));
            Assert.That(Scalar("SELECT COUNT(*) FROM Node_voltage WHERE " +
                "hour=1 AND u_node=510"), Is.EqualTo(1));
        }

        /// <summary>
        /// Проверяет сохранение границ с датой суток ПДГ и без нее без
        /// выдуманной даты графика
        /// </summary>
        /// <param name="dated">Нужно ли сохранять дату суток ПДГ вместе с
        /// границами графика</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Schedule_PreservesOptionalScheduleDate(bool dated)
        {
            var cp = _repository.GetControlPoints()[0];
            var received = new DateTime(2026, 12, 17, 12, 30, 0);
            _repository.SaveVoltageSchedule(
            [
                new VoltageBounds(cp.Id, 1, 500, 525, received,
                    dated ? received.Date : null)
            ]);
            var saved = _repository.GetVoltageSchedule().Single(item =>
                item.ControlPointId == cp.Id && item.Hour == 1);
            Assert.That(saved.ScheduleDate, Is.EqualTo(
                dated ? received.Date : (DateTime?)null));
            Assert.That(saved.ReceivedAt, Is.EqualTo(received));
            Assert.That(saved.LowerBound, Is.EqualTo(500));
            Assert.That(saved.UpperBound, Is.EqualTo(525));
        }

        /// <summary>
        /// Проверяет назначение имеющегося дополнительного узла основным у
        /// КП без основного узла
        /// </summary>
        [Test]
        public void SaveMainNode_PointWithoutMainNodeCanSelectExistingSecondary()
        {
            var cp = _repository.GetControlPoints()[0];
            Execute("UPDATE Node SET is_main=0 WHERE id_cp=" + cp.Id);
            int node = _repository.GetControlPoints().Single(
                p => p.Id == cp.Id).Nodes[0].Number;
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
        /// Пересоздает тестовую таблицу режимов с необязательным столбцом
        /// положений для проверки миграции
        /// </summary>
        /// <param name="position">Нужно ли сразу создавать position_dev;
        /// false позволяет проверить миграцию столбца</param>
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
        /// Выполняет SQL-команду в временной базе данных текущего теста
        /// </summary>
        /// <param name="sql">SQL-команда или запрос к временной копии БД</param>
        private void Execute(string sql)
        {
            using var connection = new SqliteConnection("Data Source=" + _path);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// Выполняет скалярный SQL-запрос и преобразует
        /// результат в целое число</summary>
        /// <param name="sql">SQL-команда или запрос к временной копии БД</param>
        /// <returns>Значение первой колонки первой строки
        /// результата SQL-запроса</returns>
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
