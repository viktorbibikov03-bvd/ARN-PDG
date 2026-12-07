using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Сервис ввода режима по напряжению в допустимую область. Для каждого
    /// часа и каждого КП сравнивает напряжение с границами графика и в
    /// порядке, заданном таблицей эффективности, изменяет загрузку
    /// управляемых СКРМ, состояние коммутируемых СКРМ (кроме заданных в файле
    /// smp_smzu.csv) и заданное напряжение генераторов.
    /// </summary>
    /// <remarks>
    /// Методы сервиса обращаются к ПО «Барс» и должны вызываться из потока, в
    /// котором работает модуль взаимодействия с ПО «Барс».
    /// </remarks>
    public sealed class VoltageRegulationService
    {
        /// <summary>
        /// Шаг изменения заданного напряжения на шинах генератора, кВ.
        /// </summary>
        public const double GeneratorVoltageStep = 0.3;

        /// <summary>
        /// Наибольшее число шагов изменения заданного напряжения одного
        /// генератора в часе.
        /// </summary>
        public const int MaxGeneratorSteps = 30;

        /// <summary>
        /// Наибольшее число проходов по КП в часе: повторные проходы вводят в
        /// допустимую область КП, которые еще не введены или отклонение в
        /// которых увеличилось из-за действий для других КП
        /// </summary>
        public const int MaxPasses = 3;

        /// <summary>
        /// Допустимая погрешность сравнения реактивной мощности, Мвар.
        /// </summary>
        private const double ReactivePowerTolerance = 0.01;

        /// <summary>
        /// Порог включения специального регулирования управляемого СКРМ,
        /// Мвар.
        /// </summary>
        private const double LargeControlledDeviceThreshold = 400;

        /// <summary>
        /// Шаг изменения реактивной мощности крупного управляемого СКРМ,
        /// Мвар.
        /// </summary>
        private const double LargeControlledDeviceStep = 50;

        /// <summary>
        /// Модуль взаимодействия с ПО «Барс».
        /// </summary>
        private readonly IRastrAdapter _rastrAdapter;

        /// <summary>
        /// Репозиторий БД.
        /// </summary>
        private readonly IModelDataRepository _repository;

        /// <summary>
        /// Сеанс и архив расчетов.
        /// </summary>
        private readonly CalculationArchiveService _archiveService;

        /// <summary>
        /// Протокол расчета.
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Объекты МТ, значения которых считываются для форм просмотра
        /// режима.
        /// </summary>
        private readonly ObservedObjects _observedObjects;

        /// <summary>
        /// Итоговая актуализация; задается при создании приложения.
        /// </summary>
        private readonly FinalActualizationService? _finalActualization;

        /// <summary>
        /// Создает сервис ввода режима.
        /// </summary>
        /// <param name="rastrAdapter">
        /// Модуль взаимодействия с ПО «Барс».
        /// </param>
        /// <param name="repository">
        /// Репозиторий БД.
        /// </param>
        /// <param name="archiveService">
        /// Сеанс и архив расчетов.
        /// </param>
        /// <param name="protocol">
        /// Протокол расчета.
        /// </param>
        /// <param name="observedObjects">
        /// Объекты МТ, значения которых считываются для форм просмотра
        /// режима.
        /// </param>
        /// <param name="finalActualization">
        /// Итоговая актуализация; null оставляет только ВРДО для
        /// совместимости.
        /// </param>
        public VoltageRegulationService(IRastrAdapter rastrAdapter,
            IModelDataRepository repository,
            CalculationArchiveService archiveService,
            CalculationProtocol protocol, ObservedObjects observedObjects,
            FinalActualizationService? finalActualization = null)
        {
            _rastrAdapter = rastrAdapter ?? throw new ArgumentNullException(
                nameof(rastrAdapter));
            _repository = repository ?? throw new ArgumentNullException(
                nameof(repository));
            _archiveService = archiveService
                ?? throw new ArgumentNullException(nameof(archiveService));
            _protocol = protocol ?? throw new ArgumentNullException(
                nameof(protocol));
            _observedObjects = observedObjects
                ?? throw new ArgumentNullException(nameof(observedObjects));
            _finalActualization = finalActualization;
        }

        /// <summary>
        /// Выполняет ввод режима по напряжению в допустимую область для всех
        /// часов МТ и помещает завершенный расчет в архив. Каждый расчет
        /// начинается с исходного состояния МТ, загруженной технологом.
        /// </summary>
        /// <param name="session">
        /// Исходные данные сеанса.
        /// </param>
        /// <param name="progress">
        /// Получатель процента выполнения расчета.
        /// </param>
        /// <param name="cancellationToken">
        /// Токен остановки расчета.
        /// </param>
        /// <returns>
        /// Расчет, помещенный в архив.
        /// </returns>
        /// <exception cref="OperationCanceledException">
        /// Расчет остановлен технологом.
        /// </exception>
        /// <exception cref="VrdoException">
        /// Ошибка обращения к ПО «Барс» или БД.
        /// </exception>
        public CalculationResult Run(SessionData session,
            IProgress<int>? progress, CancellationToken cancellationToken)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (session.ScheduleDiagnosticsOnly)
            {
                throw new VrdoException(
                    "Сеанс предназначен для проверки Public API",
                    "Заполните UID, отключите PublicApi.DiagnosticsOnly "
                    + "и повторно загрузите исходные данные.");
            }

            DateTime startedAt = DateTime.Now;
            _protocol.Add(ProtocolTag.Info, "Запуск процесса ВРДО",
                "МТ: " + session.MegapointPath);
            try
            {
                IReadOnlyList<Device> addedDevices;
                IReadOnlyDictionary<int, IReadOnlyList<EfficiencyItem>> tables
                    = LoadEfficiencyTables(session, out addedDevices);
                IReadOnlyList<ControlPoint> controlPoints =
                    SelectControlPoints(session);
                RegulationRun run = new RegulationRun(session, tables,
                    controlPoints, _protocol);
                run.AddedDevices.AddRange(addedDevices);
                if (_repository is IMandatoryPositionRepository)
                {
                    run.MandatoryStates =
                        new MandatoryPositionService(_repository,
                        _protocol).GetEffectiveStates(session);
                }

                IProgress<int>? regulationProgress =
                    _finalActualization == null || progress == null ? progress
                    : new RegulationProgress(progress);
                OpenMegapoint(session.MegapointPath);
                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ProcessHour(run, hour, regulationProgress,
                        cancellationToken);
                }

                RegimeSnapshot finalRegime = run.After;
                FinalActualizationOutcome? actualization = null;
                if (_finalActualization != null)
                {
                    actualization = _finalActualization.Complete(session,
                        run.After, value => progress?.Report(85
                        + value * 15 / 100), cancellationToken,
                        run.MandatoryStates);
                    finalRegime = actualization.Regime;
                    run.Unresolved.Clear();
                    run.Unresolved.AddRange(actualization.Violations);
                }

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(100);
                CalculationResult result = _archiveService.Add(session,
                    startedAt, DateTime.Now, finalRegime,
                    run.Unresolved.ToList(), run.After,
                    actualization?.MegapointPath, actualization?.CsvPath,
                    run.MandatoryStates);
                WriteSummary(run, result);
                return result;
            }
            catch (OperationCanceledException)
            {
                _protocol.Add(ProtocolTag.Info, "Расчет остановлен",
                    ("результаты незавершенного расчета в архив не "
                    + "сохраняются"));
                throw;
            }
            catch (VrdoException exception)
            {
                _protocol.Add(ProtocolTag.Error, exception.Message,
                    exception.Details);
                throw;
            }
            catch (Exception exception)
            {
                _protocol.Add(ProtocolTag.Error,
                    DataLoadService.BarsErrorMessage, exception.Message);
                throw new VrdoException(DataLoadService.BarsErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Определяет направление ввода режима.
        /// </summary>
        /// <param name="voltage">
        /// Напряжение, кВ.
        /// </param>
        /// <param name="bounds">
        /// Границы графика.
        /// </param>
        /// <returns>
        /// Направление или <c>null</c> , если напряжение в допустимой
        /// области.
        /// </returns>
        private static RegulationDirection? GetDirection(double voltage,
            VoltageBounds bounds)
        {
            if (bounds.IsAbove(voltage))
            {
                return RegulationDirection.Decrease;
            }

            if (bounds.IsBelow(voltage))
            {
                return RegulationDirection.Increase;
            }

            return null;
        }

        /// <summary>
        /// Описывает положение напряжения относительно границ графика для
        /// записи УР.
        /// </summary>
        /// <param name="voltage">
        /// Напряжение, кВ.
        /// </param>
        /// <param name="bounds">
        /// Границы графика.
        /// </param>
        /// <returns>
        /// Пояснение к записи протокола.
        /// </returns>
        private static string DescribePosition(double voltage,
            VoltageBounds bounds)
        {
            if (bounds.IsAbove(voltage))
            {
                return "выше границы графика";
            }

            return bounds.IsBelow(voltage) ? "ниже границы графика"
                : "в допустимой области";
        }

        /// <summary>
        /// Считывает действующие таблицы эффективности из БД. Справочник СКРМ
        /// сеанса дополняется СКРМ, добавленными в БД после загрузки данных,
        /// например из МТ через таблицу эффективности
        /// </summary>
        /// <param name="session">
        /// Исходные данные сеанса.
        /// </param>
        /// <param name="addedDevices">
        /// СКРМ, добавленные в справочник сеанса
        /// </param>
        /// <returns>
        /// Таблицы эффективности по коду КП.
        /// </returns>
        private IReadOnlyDictionary<int, IReadOnlyList<EfficiencyItem>>
            LoadEfficiencyTables(SessionData session,
            out IReadOnlyList<Device> addedDevices)
        {
            try
            {
                addedDevices = session.AddDevices(_repository.GetDevices());
                if (addedDevices.Count > 0)
                {
                    _protocol.Add(ProtocolTag.Info,
                        ("В расчет включены СКРМ, добавленные в БД после "
                        + "загрузки данных"), string.Join("; ",
                        addedDevices.Select(device => device.ToString())));
                }

                return EfficiencyTableService.BuildActiveTables(
                    _repository.GetEfficiencyEntries(), session.Devices);
            }
            catch (Exception exception)
            {
                throw new VrdoException(DataLoadService.DatabaseErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Отбирает КП, участвующие в расчете: с основным узлом и графиком
        /// напряжения на все часы.
        /// </summary>
        /// <param name="session">
        /// Исходные данные сеанса.
        /// </param>
        /// <returns>
        /// КП, участвующие в расчете.
        /// </returns>
        private IReadOnlyList<ControlPoint> SelectControlPoints(
            SessionData session)
        {
            List<ControlPoint> result = new List<ControlPoint>();
            foreach (ControlPoint controlPoint in session.ControlPoints)
            {
                if (controlPoint.MainNode == null)
                {
                    _protocol.Add(ProtocolTag.Warning,
                        "КП не участвует в расчете",
                        controlPoint.Name + ": не задан основной узел");
                    continue;
                }

                if (!session.Schedule.IsComplete(controlPoint.Id,
                    RegimeSnapshot.HourCount))
                {
                    _protocol.Add(ProtocolTag.Warning,
                        "КП не участвует в расчете",
                        controlPoint.Name + ": не задан график напряжения");
                    continue;
                }

                result.Add(controlPoint);
            }

            return result;
        }

        /// <summary>
        /// Открывает МТ, загруженную технологом.
        /// </summary>
        /// <param name="path">
        /// Путь к файлу МТ.
        /// </param>
        private void OpenMegapoint(string path)
        {
            try
            {
                _rastrAdapter.Open(path);
            }
            catch (Exception exception)when (!(exception is VrdoException))
            {
                throw new VrdoException(DataLoadService.BarsErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Выполняет ввод режима в одном часе МТ и считывает режим после
        /// расчета. Изменения параметров МТ после обработки часа отменяются,
        /// чтобы следующий час рассчитывался от исходного состояния.
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24).
        /// </param>
        /// <param name="progress">
        /// Получатель процента выполнения.
        /// </param>
        /// <param name="cancellationToken">
        /// Токен остановки расчета.
        /// </param>
        private void ProcessHour(RegulationRun run, int hour,
            IProgress<int>? progress, CancellationToken cancellationToken)
        {
            if (!_rastrAdapter.SelectHour(hour))
            {
                if (run.MandatoryStates.Any(s => s.Hour == hour))
                {
                    throw new VrdoException(
                        "Не удалось применить обязательные положения СКРМ",
                        "Исходный режим часа " + hour
                        + " не сошелся; результат не подтвержден.");
                }

                _protocol.Add(ProtocolTag.Warning,
                    "Час " + hour + ": расчет режима МТ не сошелся",
                    "ввод режима в этом часе не выполнялся");
                run.After.CopyHour(run.Session.InitialRegime, hour);
                progress?.Report(hour * 100 / RegimeSnapshot.HourCount);
                return;
            }

            ReadAddedDeviceModes(run, hour);
            HourState hourState = new HourState(hour);
            try
            {
                ApplyMandatoryStates(run, hourState.Hour);
                RunPasses(run, hourState, progress, cancellationToken);
                if (hourState.HasDeferredChanges && HasViolations(run, hour))
                {
                    hourState.IsSecondStage = true;
                    _protocol.Add(ProtocolTag.Info,
                        "Час " + hour + ": второй этап ввода режима",
                        ("отложенные изменения СКРМ выполняются, если "
                        + "наибольшее отклонение напряжения ")
                        + ("в КП уменьшается, даже если другой КП выходит "
                        + "за границы графика"));
                    RunPasses(run, hourState, null, cancellationToken);
                }

                foreach (var required in run.MandatoryStates.Where(s =>
                    s.Hour == hour))
                {
                    var mode = RegimeReader.ReadMode(_rastrAdapter,
                        required.Device, hour, run.Session.FixedDeviceHours);
                    if (mode == null || mode.IsOn != required.IsOn)
                    {
                        throw new VrdoException(
                            "Не выполнено обязательное положение СКРМ",
                            required.Device + "; час " + hour + "; требуется "
                            + (required.IsOn ? "Вкл" : "Откл"));
                    }
                }

                CheckControlPoints(run, hour);
                RegimeReader.ReadHour(_rastrAdapter, hour,
                    run.Session.ControlPoints, run.Session.Devices,
                    run.Session.FixedDeviceHours, _observedObjects,
                    run.After);
                progress?.Report(hour * 100 / RegimeSnapshot.HourCount);
            }
            finally
            {
                _rastrAdapter.UndoAllChanges();
            }
        }

        /// <summary>
        /// Применяет эффективные положения до оптимизации, в том числе к СКРМ
        /// вне таблиц эффективности.
        /// </summary>
        /// <param name="run">
        /// Данные текущего запуска ВРДО и эффективные положения СКРМ.
        /// </param>
        /// <param name="hour">
        /// Час суток от 1 до 24.
        /// </param>
        private void ApplyMandatoryStates(RegulationRun run, int hour)
        {
            bool changed = false;
            foreach (MandatoryDeviceState state in run.MandatoryStates.Where(
                s => s.Hour == hour))
            {
                DeviceMode? before = RegimeReader.ReadMode(_rastrAdapter,
                    state.Device, hour, run.Session.FixedDeviceHours);
                if (before == null)
                {
                    throw new VrdoException(
                        "СКРМ обязательного положения отсутствует в МТ",
                        state.Device.ToString());
                }

                if (before.IsOn == state.IsOn)
                {
                    continue;
                }

                if (state.Device.Type == DeviceType.Switched)
                {
                    _rastrAdapter.SetSwitchedDeviceState(state.Device.Number,
                        state.IsOn);
                }
                else if (_rastrAdapter is IControlledDeviceStateAdapter
                    adapter)
                {
                    adapter.SetControlledDeviceState(state.Device.Number,
                        state.IsOn);
                }
                else
                {
                    throw new VrdoException((
                        "Адаптер не поддерживает состояние управляемого "
                        + "СКРМ"), state.Device.ToString());
                }

                changed = true;
                _protocol.Add(ProtocolTag.Device,
                    "Установлено обязательное положение СКРМ",
                    state.Device + "; час " + hour + "; " + (state.IsOn
                    ? "Вкл" : "Откл") + (state.FromCsv
                    ? "; источник: smp_smzu.csv" : "; источник: БД"));
            }

            if (changed && !_rastrAdapter.CalculateRegime())
            {
                throw new VrdoException(
                    "Режим с обязательными положениями не сошелся",
                    "Час " + hour);
            }

            if (changed)
            {
                foreach (var cp in run.ControlPoints)
                {
                    if (cp.MainNode != null
                        && run.Session.InitialRegime.GetVoltage(
                        cp.MainNode.Number, hour).HasValue
                        && !_rastrAdapter.GetNodeVoltage(
                        cp.MainNode.Number).HasValue)
                    {
                        if (run.MandatoryStates.Any(s =>
                            s.Hour == hour && s.Device.Type == DeviceType.
                            Controlled && s.Device.Number == cp.MainNode.
                            Number && !s.IsOn))
                        {
                            _protocol.Add(ProtocolTag.Info,
                                "КП отключен заданным положением СКРМ",
                                cp.Name + "; узел " + cp.MainNode.Number
                                + "; час " + hour
                                + "; напряжение не оценивается по графику");
                            continue;
                        }

                        throw new VrdoException((
                            "После установки обязательных положений "
                            + "отсутствует напряжение КП"),
                            cp.Name + "; узел " + cp.MainNode.Number
                            + "; час " + hour
                            + ". Проверка графика невозможна.");
                    }
                }
            }
        }

        /// <summary>
        /// Считывает исходный режим часа СКРМ, добавленных в БД после
        /// загрузки данных, и дополняет им исходный режим сеанса
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        private void ReadAddedDeviceModes(RegulationRun run, int hour)
        {
            foreach (Device device in run.AddedDevices)
            {
                DeviceMode? mode = RegimeReader.ReadMode(_rastrAdapter,
                    device, hour, run.Session.FixedDeviceHours);
                if (mode != null)
                {
                    run.Session.InitialRegime.SetMode(mode);
                }
            }
        }

        /// <summary>
        /// Выполняет проходы по КП часа в порядке убывания отклонения
        /// напряжения, пока изменения СКРМ продолжаются, но не более
        /// <see cref="MaxPasses" /> проходов
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hourState">
        /// Состояние часа
        /// </param>
        /// <param name="progress">
        /// Получатель процента выполнения; ход сообщается в первом проходе
        /// </param>
        /// <param name="cancellationToken">
        /// Токен остановки расчета
        /// </param>
        private void RunPasses(RegulationRun run, HourState hourState,
            IProgress<int>? progress, CancellationToken cancellationToken)
        {
            int count = run.ControlPoints.Count;
            for (int pass = 1; pass <= MaxPasses; pass++)
            {
                bool isChanged = false;
                IReadOnlyList<ControlPoint> controlPoints =
                    OrderByDeviation(run, hourState.Hour);
                for (int index = 0; index < count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    isChanged |= RegulateControlPoint(run, hourState,
                        controlPoints[index], cancellationToken);
                    if (pass == 1)
                    {
                        int done = (hourState.Hour - 1) * count + index + 1;
                        progress?.Report(done * 100 / (
                            RegimeSnapshot.HourCount * count));
                    }
                }

                if (!isChanged)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// Проверяет, есть ли в часе КП расчета с напряжением вне допустимой
        /// области
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <returns>
        /// <c>true</c> , если напряжение хотя бы одного КП вне допустимой
        /// области
        /// </returns>
        private bool HasViolations(RegulationRun run, int hour)
        {
            return run.ControlPoints.Any(controlPoint => GetDeviation(run,
                controlPoint, hour) > 0);
        }

        /// <summary>
        /// Вводит в допустимую область напряжение в основном узле КП (рисунки
        /// В.1, В.2).
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="hourState">
        /// Состояние часа.
        /// </param>
        /// <param name="controlPoint">
        /// КП.
        /// </param>
        /// <param name="cancellationToken">
        /// Токен остановки расчета.
        /// </param>
        /// <returns>
        /// <c>true</c> , если выполнено хотя бы одно изменение СКРМ.
        /// </returns>
        private bool RegulateControlPoint(RegulationRun run,
            HourState hourState, ControlPoint controlPoint,
            CancellationToken cancellationToken)
        {
            // КП расчета отобраны методом SelectControlPoints: основной узел
            // и график на все часы заданы.
            VoltageBounds bounds = run.Session.Schedule.GetBounds(
                controlPoint.Id, hourState.Hour)!;
            ControlPointNode mainNode = controlPoint.MainNode!;
            double? voltage = _rastrAdapter.GetNodeVoltage(mainNode.Number);
            if (!voltage.HasValue)
            {
                return false;
            }

            RegulationDirection? direction = GetDirection(voltage.Value,
                bounds);
            if (!direction.HasValue)
            {
                return false;
            }

            ProtocolEntry hourEntry = run.GetHourEntry(controlPoint,
                hourState.Hour, voltage.Value, bounds);
            IReadOnlyList<EfficiencyItem> items =
                run.GetEfficiencyTable(controlPoint.Id);
            bool isChanged = false;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DeviceChange? change = FindNextChange(run, hourState,
                    controlPoint, items, direction.Value, hourEntry);
                if (change == null)
                {
                    break;
                }

                if (ApplyChange(run, hourState, controlPoint, change,
                    hourEntry, mainNode.Number, bounds))
                {
                    isChanged = true;
                }

                voltage = _rastrAdapter.GetNodeVoltage(mainNode.Number);
                if (!voltage.HasValue || GetDirection(voltage.Value,
                    bounds) != direction)
                {
                    break;
                }
            }

            return isChanged;
        }

        /// <summary>
        /// Ищет первое по порядку таблицы эффективности СКРМ, у которого есть
        /// резерв реактивной мощности в требуемом направлении.
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="hourState">
        /// Состояние часа.
        /// </param>
        /// <param name="controlPoint">
        /// КП.
        /// </param>
        /// <param name="items">
        /// Таблица эффективности КП.
        /// </param>
        /// <param name="direction">
        /// Направление ввода режима.
        /// </param>
        /// <param name="hourEntry">
        /// Запись протокола о регулируемом КП и часе.
        /// </param>
        /// <returns>
        /// Изменение СКРМ или <c>null</c> , если резервы исчерпаны.
        /// </returns>
        private DeviceChange? FindNextChange(RegulationRun run,
            HourState hourState, ControlPoint controlPoint,
            IReadOnlyList<EfficiencyItem> items,
            RegulationDirection direction, ProtocolEntry hourEntry)
        {
            foreach (EfficiencyItem item in items)
            {
                Device device = item.Device;
                if (!hourState.IsAvailable(controlPoint.Id,
                    device.Id) || hourState.IsLocked(device.Id, direction))
                {
                    continue;
                }

                if (device.Type == DeviceType.Controlled
                    && run.Session.IsSmpVzdNodeFixed(device.Number,
                    hourState.Hour))
                {
                    hourState.MarkExhausted(controlPoint.Id, device.Id);
                    _protocol.Add(ProtocolTag.Info,
                        "СКРМ пропущено: узел задан в smp_vzd.csv",
                        device + "; узел " + device.Number + "; час "
                        + hourState.Hour, hourEntry);
                    continue;
                }

                MandatoryDeviceState? mandatory =
                    run.MandatoryStates.FirstOrDefault(s =>
                    s.Hour == hourState.Hour && s.Device.Id == device.Id);
                if (mandatory != null && (device.Type == DeviceType.Switched
                    || !mandatory.IsOn))
                {
                    continue;
                }

                DeviceChange? change;
                switch (device.Type)
                {
                    case DeviceType.Controlled:
                        change = CreateControlledChange(run, hourState,
                            controlPoint, device, direction);
                        break;
                    case DeviceType.Switched:
                        change = run.Session.IsFixed(device.Id,
                            hourState.Hour) ? null
                            : CreateSwitchedChange(device, direction);
                        break;
                    default:
                        change = CreateGeneratorChange(run, hourState, device,
                            direction);
                        break;
                }

                if (change != null)
                {
                    return change;
                }
            }

            return null;
        }

        /// <summary>
        /// Для СКРМ с исходным пределом по модулю больше 400 Мвар задает
        /// среднее напряжение в собственном узле КП либо меняет Q шагом до 50
        /// Мвар при регулировании другого узла. Для остальных СКРМ сохраняет
        /// изменение до Qmin или Qmax.
        /// </summary>
        /// <param name="run">
        /// Данные расчета и исходные пределы СКРМ.
        /// </param>
        /// <param name="hourState">
        /// Состояние текущего часа.
        /// </param>
        /// <param name="controlPoint">
        /// Регулируемый КП.
        /// </param>
        /// <param name="device">
        /// СКРМ.
        /// </param>
        /// <param name="direction">
        /// Направление ввода режима.
        /// </param>
        /// <returns>
        /// Изменение или <c>null</c> , если резерва нет.
        /// </returns>
        private DeviceChange? CreateControlledChange(RegulationRun run,
            HourState hourState, ControlPoint controlPoint, Device device,
            RegulationDirection direction)
        {
            ControlledDeviceState? state = _rastrAdapter.GetControlledDevice(
                device.Number);
            if (state == null || !state.IsOn)
            {
                return null;
            }

            // После фиксации Q адаптер задает qmin = qmax = Q. Физический
            // диапазон
            // и принадлежность к крупным СКРМ определяются по исходному
            // снимку часа.
            DeviceMode? initial = run.Session.InitialRegime.GetMode(device.Id,
                hourState.Hour);
            double originalMin = initial?.MinReactivePower
                ?? state.MinReactivePower;
            double originalMax = initial?.MaxReactivePower
                ?? state.MaxReactivePower;
            if (Math.Abs(originalMin) > LargeControlledDeviceThreshold
                || Math.Abs(originalMax) > LargeControlledDeviceThreshold)
            {
                if (device.Number == controlPoint.MainNode!.Number)
                {
                    VoltageBounds bounds = run.Session.Schedule.GetBounds(
                        controlPoint.Id, hourState.Hour)!;
                    double setVoltage = (bounds.LowerBound
                        + bounds.UpperBound) / 2;
                    if (Math.Abs(state.SetVoltage - setVoltage) <=
                        VoltageBounds.Tolerance
                        && Math.Abs(state.MinReactivePower - originalMin) <=
                        ReactivePowerTolerance
                        && Math.Abs(state.MaxReactivePower - originalMax) <=
                        ReactivePowerTolerance)
                    {
                        return null;
                    }

                    return new DeviceChange(device, direction,
                        device.TypeName + " · Uзад: "
                        + ValueFormat.Voltage(state.SetVoltage) + " → "
                        + ValueFormat.Voltage(setVoltage)
                        + " кВ; диапазон Q: " + ValueFormat.Power(originalMin)
                        + "…" + ValueFormat.Power(originalMax) + " Мвар",
                        () => _rastrAdapter.SetControlledDeviceVoltage(
                        device.Number, setVoltage, originalMin, originalMax),
                        null);
                }

                double stepTarget = direction == RegulationDirection.Decrease
                    ? Math.Max(originalMin,
                    state.ReactivePower - LargeControlledDeviceStep)
                    : Math.Min(originalMax,
                    state.ReactivePower + LargeControlledDeviceStep);
                stepTarget = Math.Clamp(stepTarget, originalMin, originalMax);
                if (Math.Abs(stepTarget - state.ReactivePower) <=
                    ReactivePowerTolerance || (Math.Abs(
                    state.MinReactivePower - stepTarget) <=
                    ReactivePowerTolerance && Math.Abs(
                    state.MaxReactivePower - stepTarget) <=
                    ReactivePowerTolerance))
                {
                    return null;
                }

                return new DeviceChange(device, direction,
                    device.TypeName + " · Q: "
                    + ValueFormat.Power(state.ReactivePower) + " → "
                    + ValueFormat.Power(stepTarget)
                    + " Мвар (шаг не более 50 Мвар)",
                    () => _rastrAdapter.SetControlledDeviceReactivePower(
                    device.Number, stepTarget), null);
            }

            double target;
            string limitName;
            if (direction == RegulationDirection.Decrease)
            {
                if (state.ReactivePower <= state.MinReactivePower
                    + ReactivePowerTolerance)
                {
                    return null;
                }

                target = state.MinReactivePower;
                limitName = "Qmin";
            }
            else
            {
                if (state.ReactivePower >= state.MaxReactivePower -
                    ReactivePowerTolerance)
                {
                    return null;
                }

                target = state.MaxReactivePower;
                limitName = "Qmax";
            }

            // qg может иметь остаточное отклонение от заданного Q. Проверяем
            // саму
            // команду qmin/qmax, чтобы повторно не задавать уже установленный
            // предел.
            if (Math.Abs(state.MinReactivePower - target) <=
                ReactivePowerTolerance && Math.Abs(
                state.MaxReactivePower - target) <= ReactivePowerTolerance)
            {
                return null;
            }

            string description = device.TypeName + " · Q: "
                + ValueFormat.Power(state.ReactivePower) + " → "
                + ValueFormat.Power(target) + " Мвар (" + limitName + ")";
            return new DeviceChange(device, direction, description,
                () => _rastrAdapter.SetControlledDeviceReactivePower(
                device.Number, target), null);
        }

        /// <summary>
        /// Формирует изменение состояния коммутируемого СКРМ: при снижении
        /// напряжения включается реактор или отключается БСК, при повышении —
        /// отключается реактор или включается БСК.
        /// </summary>
        /// <param name="device">
        /// СКРМ.
        /// </param>
        /// <param name="direction">
        /// Направление ввода режима.
        /// </param>
        /// <returns>
        /// Изменение или <c>null</c> , если СКРМ уже в нужном состоянии.
        /// </returns>
        private DeviceChange? CreateSwitchedChange(Device device,
            RegulationDirection direction)
        {
            SwitchedDeviceState? state = _rastrAdapter.GetSwitchedDevice(
                device.Number);
            if (state == null)
            {
                return null;
            }

            bool isCapacitorBank = device.IsCapacitorBank;
            bool targetState = direction == RegulationDirection.Decrease
                ? !isCapacitorBank : isCapacitorBank;
            if (state.IsOn == targetState)
            {
                return null;
            }

            string stateText;
            if (isCapacitorBank)
            {
                stateText = targetState ? "БСК включена" : "БСК отключена";
            }
            else
            {
                stateText = targetState ? "реактор включен"
                    : "реактор отключен";
            }

            return new DeviceChange(device, direction,
                device.TypeName + " · " + stateText,
                () => _rastrAdapter.SetSwitchedDeviceState(device.Number,
                targetState), null);
        }

        /// <summary>
        /// Формирует изменение заданного напряжения vzd узла генератора на
        /// 0,3 кВ: снижение, если загрузка узла qg выше qmin, или повышение,
        /// если qg ниже qmax. Генератор изменяется, пока qg не станет равна
        /// qmin или qmax; отключенный генератор пропускается.
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="hourState">
        /// Состояние часа.
        /// </param>
        /// <param name="device">
        /// СКРМ генератора.
        /// </param>
        /// <param name="direction">
        /// Направление ввода режима.
        /// </param>
        /// <returns>
        /// Изменение или <c>null</c> , если резерва нет.
        /// </returns>
        private DeviceChange? CreateGeneratorChange(RegulationRun run,
            HourState hourState, Device device, RegulationDirection direction)
        {
            if (hourState.GetGeneratorSteps(device.Id) >= MaxGeneratorSteps)
            {
                return null;
            }

            GeneratorState? state = _rastrAdapter.GetGenerator(device.Number);
            if (state == null || !state.IsOn || state.SetVoltage <= 0)
            {
                return null;
            }

            ReactivePowerLimits limits = RegimeReader.GetGeneratorLimits(
                state);
            if (limits.Range <= ReactivePowerTolerance)
            {
                return null;
            }

            double target;
            if (direction == RegulationDirection.Decrease)
            {
                if (state.ReactivePower <= limits.Min
                    + ReactivePowerTolerance)
                {
                    return null;
                }

                target = state.SetVoltage - GeneratorVoltageStep;
            }
            else
            {
                if (state.ReactivePower >= limits.Max - ReactivePowerTolerance
                    )
                {
                    return null;
                }

                target = state.SetVoltage + GeneratorVoltageStep;
            }

            target = Math.Round(target, 3);
            int nodeNumber = state.NodeNumber;
            string description = device.TypeName + " · Uзад: "
                + ValueFormat.Voltage(state.SetVoltage) + " → "
                + ValueFormat.Voltage(target) + " кВ (qg = "
                + ValueFormat.Power(state.ReactivePower)
                + " Мвар, qmin…qmax = " + ValueFormat.Power(limits.Min) + "…"
                + ValueFormat.Power(limits.Max) + ")";
            return new DeviceChange(device, direction, description,
                () => _rastrAdapter.SetNodeSetVoltage(nodeNumber, target),
                state.ReactivePower);
        }

        /// <summary>
        /// Упорядочивает КП расчета по убыванию отклонения напряжения в
        /// основном узле от допустимой области: первым обрабатывается КП с
        /// наибольшим отклонением. КП в допустимой области и КП без
        /// напряжения в основном узле обрабатываются последними в порядке
        /// справочника
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <returns>
        /// КП расчета в порядке обработки
        /// </returns>
        private IReadOnlyList<ControlPoint> OrderByDeviation(
            RegulationRun run, int hour)
        {
            return run.ControlPoints.Select(controlPoint =>
                new { ControlPoint = controlPoint,
                Deviation = GetDeviation(run, controlPoint,
                hour) }).OrderByDescending(item =>
                item.Deviation).Select(item => item.ControlPoint).ToList();
        }

        /// <summary>
        /// Возвращает отклонение напряжения в основном узле КП от допустимой
        /// области
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="controlPoint">
        /// КП расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <returns>
        /// Отклонение, кВ; 0, если напряжение в допустимой области или не
        /// рассчитано
        /// </returns>
        private double GetDeviation(RegulationRun run,
            ControlPoint controlPoint, int hour)
        {
            double? voltage = _rastrAdapter.GetNodeVoltage(
                controlPoint.MainNode!.Number);
            return voltage.HasValue ? run.Session.Schedule.GetBounds(
                controlPoint.Id, hour)!.GetDeviation(voltage.Value) : 0;
        }

        /// <summary>
        /// Возвращает КП расчета, кроме заданного, напряжение в основном узле
        /// которых находится в допустимой области
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <param name="excluded">
        /// КП, для которого выполняется ввод режима
        /// </param>
        /// <returns>
        /// КП в допустимой области
        /// </returns>
        private IReadOnlyList<ControlPoint> GetControlPointsInBounds(
            RegulationRun run, int hour, ControlPoint excluded)
        {
            List<ControlPoint> result = new List<ControlPoint>();
            foreach (ControlPoint controlPoint in run.ControlPoints)
            {
                if (controlPoint.Id == excluded.Id)
                {
                    continue;
                }

                double? voltage = _rastrAdapter.GetNodeVoltage(
                    controlPoint.MainNode!.Number);
                if (voltage.HasValue && run.Session.Schedule.GetBounds(
                    controlPoint.Id, hour)!.Contains(voltage.Value))
                {
                    result.Add(controlPoint);
                }
            }

            return result;
        }

        /// <summary>
        /// Проверяет, остались ли КП в допустимой области после изменения
        /// СКРМ
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <param name="controlPoints">
        /// КП, которые до изменения были в допустимой области
        /// </param>
        /// <returns>
        /// Описание первого КП, вышедшего за границы графика, или <c>null
        ///</c>
        /// </returns>
        private string? FindViolation(RegulationRun run, int hour,
            IReadOnlyList<ControlPoint> controlPoints)
        {
            foreach (ControlPoint controlPoint in controlPoints)
            {
                double? voltage = _rastrAdapter.GetNodeVoltage(
                    controlPoint.MainNode!.Number);
                if (!voltage.HasValue)
                {
                    return controlPoint.Name
                        + ": нет напряжения в основном узле КП";
                }

                VoltageBounds bounds = run.Session.Schedule.GetBounds(
                    controlPoint.Id, hour)!;
                if (!bounds.Contains(voltage.Value))
                {
                    return controlPoint.Name + ": "
                        + RegulationRun.DescribeVoltage(voltage.Value,
                        bounds);
                }
            }

            return null;
        }

        /// <summary>
        /// Применяет изменение СКРМ и рассчитывает установившийся режим.
        /// Изменение отменяется и СКРМ исключается из перебора для КП в этом
        /// часе, если режим не сошелся, изменение генератора не повлияло на
        /// его загрузку или управляемое СКРМ не изменило ни Q, ни напряжение
        /// регулируемого КП. Если напряжение в другом КП расчета, которое
        /// было в допустимой области, вышло за границы графика, решение
        /// принимает метод <see cref="AcceptViolation" />
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hourState">
        /// Состояние часа.
        /// </param>
        /// <param name="controlPoint">
        /// КП.
        /// </param>
        /// <param name="change">
        /// Изменение СКРМ.
        /// </param>
        /// <param name="hourEntry">
        /// Запись протокола о часе КП.
        /// </param>
        /// <param name="mainNodeNumber">
        /// Номер основного узла КП.
        /// </param>
        /// <param name="bounds">
        /// Границы графика.
        /// </param>
        /// <returns>
        /// <c>true</c> , если изменение выполнено.
        /// </returns>
        private bool ApplyChange(RegulationRun run, HourState hourState,
            ControlPoint controlPoint, DeviceChange change,
            ProtocolEntry hourEntry, int mainNodeNumber, VoltageBounds bounds)
        {
            Device device = change.Device;
            IReadOnlyList<ControlPoint> protectedPoints =
                GetControlPointsInBounds(run, hourState.Hour, controlPoint);
            IReadOnlyDictionary<int, double> deviationsBefore =
                GetDeviations(run, hourState.Hour);
            ControlledDeviceState? controlledBefore =
                device.Type == DeviceType.Controlled
                ? _rastrAdapter.GetControlledDevice(device.Number) : null;
            double? voltageBefore = controlledBefore == null ? null
                : _rastrAdapter.GetNodeVoltage(mainNodeNumber);
            change.Apply();
            _protocol.Add(ProtocolTag.Device, device.ToString(),
                change.Description, hourEntry);
            if (!_rastrAdapter.CalculateRegime())
            {
                _rastrAdapter.UndoLastChange();
                bool isRestored = _rastrAdapter.CalculateRegime();
                string details = isRestored ? device.ToString()
                    : device.ToString()
                    + "; повторный расчет исходного режима не сошелся";
                _protocol.Add(ProtocolTag.Warning,
                    "Режим не сошелся, изменение отменено", details,
                    hourEntry);
                hourState.MarkExhausted(controlPoint.Id, device.Id);
                return false;
            }

            if (controlledBefore != null && voltageBefore.HasValue)
            {
                ControlledDeviceState? controlledAfter =
                    _rastrAdapter.GetControlledDevice(device.Number);
                double? voltageAfter =
                    _rastrAdapter.GetNodeVoltage(mainNodeNumber);
                if (controlledAfter != null && voltageAfter.HasValue
                    && Math.Abs(controlledAfter.ReactivePower -
                    controlledBefore.ReactivePower) <= ReactivePowerTolerance
                    && Math.Abs(voltageAfter.Value - voltageBefore.Value) <=
                    VoltageBounds.Tolerance)
                {
                    _rastrAdapter.UndoLastChange();
                    bool isRestored = _rastrAdapter.CalculateRegime();
                    string details = device.ToString() + "; Q: "
                        + ValueFormat.Power(controlledBefore.ReactivePower)
                        + " → " + ValueFormat.Power(
                        controlledAfter.ReactivePower) + " Мвар; U: "
                        + ValueFormat.Voltage(voltageBefore.Value) + " → "
                        + ValueFormat.Voltage(voltageAfter.Value) + " кВ"
                        + (isRestored ? string.Empty
                        : "; восстановительный расчет не сошелся");
                    _protocol.Add(ProtocolTag.Warning,
                        ("Управляемое СКРМ не изменило Q и напряжение КП, "
                        + "изменение отменено"), details, hourEntry);
                    hourState.MarkExhausted(controlPoint.Id, device.Id);
                    return false;
                }
            }

            GeneratorState? generatorAfter = null;
            if (device.Type == DeviceType.Generator)
            {
                hourState.AddGeneratorStep(device.Id);
                generatorAfter = _rastrAdapter.GetGenerator(device.Number);
                if (generatorAfter != null
                    && change.ReactivePowerBefore.HasValue
                    && Math.Abs(generatorAfter.ReactivePower - change.
                    ReactivePowerBefore.Value) < ReactivePowerTolerance)
                {
                    _rastrAdapter.UndoLastChange();
                    _rastrAdapter.CalculateRegime();
                    _protocol.Add(ProtocolTag.Warning,
                        ("Загрузка генератора не изменилась, изменение "
                        + "отменено"), device.ToString(), hourEntry);
                    hourState.MarkExhausted(controlPoint.Id, device.Id);
                    return false;
                }
            }

            string? violation = FindViolation(run, hourState.Hour,
                protectedPoints);
            if (violation != null && !AcceptViolation(run, hourState,
                controlPoint, device, violation, deviationsBefore, hourEntry))
            {
                return false;
            }

            if (generatorAfter != null && run.Session.IsSmpVzdNodeFixed(
                generatorAfter.NodeNumber, hourState.Hour))
            {
                try
                {
                    if (SmpVzdVoltageService.Save(run.Session,
                        generatorAfter.NodeNumber, hourState.Hour,
                        generatorAfter.SetVoltage))
                    {
                        _protocol.Add(ProtocolTag.Info,
                            "Задание генератора сохранено в smp_vzd.csv",
                            device + "; узел " + generatorAfter.NodeNumber
                            + "; час " + hourState.Hour + "; Uзад: "
                            + ValueFormat.Voltage(generatorAfter.SetVoltage)
                            + " кВ", hourEntry);
                    }
                }
                catch (VrdoException)
                {
                    _rastrAdapter.UndoLastChange();
                    _rastrAdapter.CalculateRegime();
                    throw;
                }
            }

            hourState.RegisterChange(device.Id, change.Direction);
            double? voltage = _rastrAdapter.GetNodeVoltage(mainNodeNumber);
            if (voltage.HasValue)
            {
                _protocol.Add(ProtocolTag.Regime,
                    "Расчет УР: U = " + ValueFormat.Voltage(voltage.Value)
                    + " кВ", DescribePosition(voltage.Value, bounds),
                    hourEntry);
            }
            else
            {
                _protocol.Add(ProtocolTag.Regime,
                    "Расчет УР: нет напряжения в основном узле КП", null,
                    hourEntry);
            }

            return true;
        }

        /// <summary>
        /// Решает, сохранить ли изменение СКРМ, которое вывело за границы
        /// графика другой КП. На первом этапе изменение отменяется и
        /// откладывается до второго этапа. На втором этапе изменение
        /// сохраняется, если наибольшее отклонение напряжения среди КП
        /// расчета уменьшилось, иначе изменение отменяется и СКРМ исключается
        /// из перебора для КП в этом часе
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hourState">
        /// Состояние часа
        /// </param>
        /// <param name="controlPoint">
        /// КП, для которого выполнено изменение
        /// </param>
        /// <param name="device">
        /// Измененное СКРМ
        /// </param>
        /// <param name="violation">
        /// Описание КП, вышедшего за границы графика
        /// </param>
        /// <param name="deviationsBefore">
        /// Отклонения напряжения в КП до изменения по коду КП
        /// </param>
        /// <param name="hourEntry">
        /// Запись протокола о часе КП
        /// </param>
        /// <returns>
        /// <c>true</c> , если изменение сохранено
        /// </returns>
        private bool AcceptViolation(RegulationRun run, HourState hourState,
            ControlPoint controlPoint, Device device, string violation,
            IReadOnlyDictionary<int, double> deviationsBefore,
            ProtocolEntry hourEntry)
        {
            if (!hourState.IsSecondStage)
            {
                _rastrAdapter.UndoLastChange();
                _rastrAdapter.CalculateRegime();
                _protocol.Add(ProtocolTag.Warning,
                    ("Изменение отложено: напряжение в другом КП вышло за "
                    + "границы графика"), device.ToString() + "; "
                    + violation, hourEntry);
                hourState.MarkDeferred(controlPoint.Id, device.Id);
                return false;
            }

            double maxBefore = deviationsBefore.Values.DefaultIfEmpty(0).Max(
                );
            double maxAfter = GetMaxDeviation(run, hourState.Hour,
                deviationsBefore.Keys);
            string details = device.ToString() + "; " + violation
                + "; наибольшее отклонение: " + FormatDeviation(maxBefore)
                + " → " + FormatDeviation(maxAfter);
            if (maxAfter < maxBefore - VoltageBounds.Tolerance)
            {
                _protocol.Add(ProtocolTag.Warning,
                    ("Изменение принято с выходом за границы графика "
                    + "другого КП"), details, hourEntry);
                return true;
            }

            _rastrAdapter.UndoLastChange();
            _rastrAdapter.CalculateRegime();
            _protocol.Add(ProtocolTag.Warning,
                ("Изменение отменено: наибольшее отклонение "
                + "напряжения в КП не уменьшилось"), details, hourEntry);
            hourState.MarkExhausted(controlPoint.Id, device.Id);
            return false;
        }

        /// <summary>
        /// Возвращает отклонения напряжения от допустимой области в КП
        /// расчета, напряжение в основном узле которых рассчитано
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <returns>
        /// Отклонения, кВ, по коду КП
        /// </returns>
        private IReadOnlyDictionary<int, double> GetDeviations(
            RegulationRun run, int hour)
        {
            Dictionary<int, double> result = new Dictionary<int, double>();
            foreach (ControlPoint controlPoint in run.ControlPoints)
            {
                double? voltage = _rastrAdapter.GetNodeVoltage(
                    controlPoint.MainNode!.Number);
                if (voltage.HasValue)
                {
                    result[controlPoint.Id] = run.Session.Schedule.GetBounds(
                        controlPoint.Id, hour)!.GetDeviation(voltage.Value);
                }
            }

            return result;
        }

        /// <summary>
        /// Возвращает наибольшее отклонение напряжения от допустимой области
        /// среди заданных КП
        /// </summary>
        /// <param name="run">
        /// Данные расчета
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <param name="controlPointIds">
        /// Коды КП
        /// </param>
        /// <returns>
        /// Наибольшее отклонение, кВ; бесконечность, если в основном узле КП
        /// нет напряжения
        /// </returns>
        private double GetMaxDeviation(RegulationRun run, int hour,
            IEnumerable<int> controlPointIds)
        {
            HashSet<int> ids = new HashSet<int>(controlPointIds);
            double result = 0;
            foreach (ControlPoint controlPoint in run.ControlPoints.Where(
                item => ids.Contains(item.Id)))
            {
                double? voltage = _rastrAdapter.GetNodeVoltage(
                    controlPoint.MainNode!.Number);
                double deviation = voltage.HasValue
                    ? run.Session.Schedule.GetBounds(controlPoint.Id,
                    hour)!.GetDeviation(voltage.Value)
                    : double.PositiveInfinity;
                result = Math.Max(result, deviation);
            }

            return result;
        }

        /// <summary>
        /// Форматирует отклонение напряжения для протокола
        /// </summary>
        /// <param name="deviation">
        /// Отклонение, кВ
        /// </param>
        /// <returns>
        /// Отклонение в кВ или «нет напряжения»
        /// </returns>
        private static string FormatDeviation(double deviation)
        {
            return double.IsPositiveInfinity(deviation) ? "нет напряжения"
                : ValueFormat.Voltage(deviation) + " кВ";
        }

        /// <summary>
        /// Проверяет напряжение во всех КП после ввода режима в часе и
        /// регистрирует КП, в которых напряжение не введено в допустимую
        /// область.
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24).
        /// </param>
        private void CheckControlPoints(RegulationRun run, int hour)
        {
            foreach (ControlPoint controlPoint in run.ControlPoints)
            {
                VoltageBounds bounds = run.Session.Schedule.GetBounds(
                    controlPoint.Id, hour)!;
                double? voltage = _rastrAdapter.GetNodeVoltage(
                    controlPoint.MainNode!.Number);
                if (!voltage.HasValue || bounds.Contains(voltage.Value))
                {
                    continue;
                }

                ProtocolEntry hourEntry = run.GetHourEntry(controlPoint, hour,
                    voltage.Value, bounds);
                _protocol.Add(ProtocolTag.Warning, "Не введено",
                    RegulationRun.DescribeVoltage(voltage.Value, bounds),
                    hourEntry);
                run.Unresolved.Add(new UnresolvedViolation(controlPoint, hour,
                    voltage.Value, bounds));
            }
        }

        /// <summary>
        /// Записывает в протокол итог расчета.
        /// </summary>
        /// <param name="run">
        /// Данные расчета.
        /// </param>
        /// <param name="result">
        /// Расчет, помещенный в архив.
        /// </param>
        private void WriteSummary(RegulationRun run, CalculationResult result)
        {
            string details = "КП в расчете: " + run.ControlPoints.Count
                + "; часов с выходом за границы графика: "
                + run.ViolationCount + "; не введено: "
                + run.Unresolved.Count;
            if (run.Unresolved.Count == 0)
            {
                _protocol.Add(ProtocolTag.Info, "Расчет завершен успешно",
                    details + "; напряжение во всех КП в допустимой области");
            }
            else
            {
                _protocol.Add(ProtocolTag.Info, "Расчет завершен", details);
                string list = string.Join("; ", run.Unresolved.GroupBy(item =>
                    item.ControlPoint.Name).Select(group =>
                    group.Key + ": " + FormatHours(group.Select(item =>
                    item.Hour))));
                _protocol.Add(ProtocolTag.Warning,
                    "Напряжение не введено в допустимую область", list);
            }

            _protocol.Add(ProtocolTag.Info,
                "Расчет №" + result.Number + " сохранен в архив",
                result.StartedAt.ToString("dd.MM.yyyy HH:mm:ss"));
        }

        /// <summary>
        /// Прогресс ВРДО занимает первые 85 процентов; остальное отведено
        /// актуализации.
        /// </summary>
        private sealed class RegulationProgress : IProgress<int>
        {
            /// <summary>
            /// Получатель общего прогресса расчета и итоговой актуализации.
            /// </summary>
            private readonly IProgress<int> _target;

            /// <summary>
            /// Создает преобразователь прогресса ВРДО в первые 85 процентов.
            /// </summary>
            /// <param name="target">
            /// Получатель общего прогресса в диапазоне от 0 до 100.
            /// </param>
            internal RegulationProgress(IProgress<int> target)
            {
                _target = target;
            }

            /// <summary>
            /// Передает прогресс этапа ВРДО в шкале общего расчета.
            /// </summary>
            /// <param name="value">
            /// Завершенная доля этапа ВРДО, в процентах.
            /// </param>
            public void Report(int value)
            {
                _target.Report(value * 85 / 100);
            }
        }

        /// <summary>
        /// Форматирует перечень часов.
        /// </summary>
        /// <param name="hours">
        /// Часы суток.
        /// </param>
        /// <returns>
        /// Строка вида «час 7» или «часы 1, 2, 5».
        /// </returns>
        private static string FormatHours(IEnumerable<int> hours)
        {
            List<int> list = hours.Distinct().OrderBy(hour => hour).ToList();
            return (list.Count == 1 ? "час " : "часы ") + string.Join(", ",
                list);
        }
    }
}
