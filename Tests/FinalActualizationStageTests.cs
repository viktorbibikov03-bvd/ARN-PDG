using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки чтения и контроля итоговой МТ после разделения этапов
    /// </summary>
    [TestFixture]
    public sealed class FinalActualizationStageTests
    {
        /// <summary>
        /// Рабочий каталог тестового макроса
        /// </summary>
        private string _directory = string.Empty;

        /// <summary>
        /// Модель исходного и актуализированного режима
        /// </summary>
        private RegulationScenario _scenario = null!;

        /// <summary>
        /// Исходный сеанс до запуска макроса
        /// </summary>
        private SessionData _session = null!;

        /// <summary>
        /// Сервис итоговой актуализации
        /// </summary>
        private FinalActualizationService _service = null!;

        /// <summary>
        /// Создает тестовый макрос и каталог CSV
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "vrdo_macro_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _scenario = new RegulationScenario();
            _session = _scenario.CreateSession();

            _scenario.Adapter.ActualizationMacro = (source, voltage, write) =>
            {
                write(Path.Combine(_directory, "smp_smzu.csv"));
                return Path.Combine(_directory, "actual.mptsmz");
            };

            _service = new FinalActualizationService(_scenario.Adapter,
                new SmpSmzuCsvWriter(), _scenario.Protocol,
                RegulationScenario.Observed);
        }

        /// <summary>
        /// Удаляет каталог, созданный самим тестом
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directory, true);
        }

        /// <summary>
        /// Итог читается без повторных расчетов всех часов
        /// </summary>
        [Test]
        public void Complete_ReadsActualVoltagesAndGroupsViolations()
        {
            _scenario.SetVoltage(1, 530);
            var progress = new List<int>();

            var result = _service.Complete(_session, _session.InitialRegime,
                progress.Add, CancellationToken.None);

            Assert.That(result.Regime.GetVoltage(RegulationScenario.MainNode,
                1), Is.EqualTo(530));
            Assert.That(result.Violations.Single().Hour, Is.EqualTo(1));
            Assert.That(result.MegapointPath,
                Is.EqualTo(Path.Combine(_directory, "actual.mptsmz")));
            var parent = _scenario.Protocol.GetEntries().Single(entry =>
                entry.Message == "После актуализации напряжение вне графика");
            Assert.That(_scenario.Protocol.GetEntries().Any(entry =>
                entry.Parent == parent && entry.Message == "Барнаульская"
                && entry.Details.Contains("час 1")), Is.True);
            Assert.That(progress.Last(), Is.EqualTo(100));
            Assert.That(_scenario.Adapter.RegimeCalculationCount, Is.Zero);
            Assert.That(File.Exists(Path.Combine(_directory, "smp_smzu.csv")),
                Is.True);
        }

        /// <summary>
        /// Нарушенное обязательное состояние не подтверждается
        /// </summary>
        [Test]
        public void Complete_UnexpectedDeviceStateRejectsResult()
        {
            Device device = _session.Devices.Single(item =>
                item.Id == RegulationScenario.ControlledId);
            var required = new[] { new MandatoryDeviceState(device, 1,
                false, false) };

            VrdoException error = Assert.Throws<VrdoException>(() =>
                _service.Complete(_session, _session.InitialRegime, null,
                    CancellationToken.None, required))!;

            Assert.That(error.Message, Does.Contain(
                "нарушено обязательное состояние СКРМ"));
            Assert.That(error.Details, Does.Contain("час 1"));
        }

        /// <summary>
        /// Потерянный узел не принимается за нормальное напряжение
        /// </summary>
        [Test]
        public void Complete_MissingVoltageRejectsResult()
        {
            _scenario.Adapter.NodeLossCondition = node =>
                node == RegulationScenario.MainNode;

            VrdoException error = Assert.Throws<VrdoException>(() =>
                _service.Complete(_session, _session.InitialRegime, null,
                    CancellationToken.None))!;

            Assert.That(error.Message,
                Is.EqualTo("После актуализации отсутствует напряжение КП"));
        }

        /// <summary>
        /// Ошибка ReadPnt не публикует неполный итоговый режим
        /// </summary>
        [Test]
        public void Complete_UnreadableHourRejectsResult()
        {
            _scenario.Adapter.SavedPointReader = hour => hour != 2
                && _scenario.Adapter.SelectHour(hour);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                _service.Complete(_session, _session.InitialRegime, null,
                    CancellationToken.None))!;

            Assert.That(error.Message,
                Is.EqualTo("Не удалось прочитать результат актуализации"));
            Assert.That(error.Details, Does.Contain("час 2"));
        }
    }
}
