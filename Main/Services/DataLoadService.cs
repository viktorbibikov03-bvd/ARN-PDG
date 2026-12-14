using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Schedules;
using VrdoPdg.Model.SmpSmzu;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Сервис загрузки данных: проверяет исходные файлы, считывает МТ,
    /// smp_smzu.csv и smp_vzd.csv, получает границы графиков напряжений,
    /// сохраняет данные в БД и передает исходные данные в сеанс.
    /// </summary>
    /// <remarks>
    /// Методы сервиса обращаются к ПО «Барс» и должны вызываться из потока, в
    /// котором работает модуль взаимодействия с ПО «Барс».
    /// </remarks>
    public sealed class DataLoadService
    {
        /// <summary>
        /// Сообщение об ошибке обращения к ПО «Барс».
        /// </summary>
        public const string BarsErrorMessage = "Ошибка обращения к ПО «Барс»";

        /// <summary>
        /// Сообщение об ошибке обращения к БД.
        /// </summary>
        public const string DatabaseErrorMessage =
            "Ошибка обращения к базе данных";

        /// <summary>
        /// Предупреждение о недоступности ОИК «СК-11».
        /// </summary>
        public const string ScheduleNotUpdatedMessage =
            "Не обновлены данные для проведения расчета";

        /// <summary>
        /// Наибольшее допустимое задание напряжения в smp_vzd.csv, кВ.
        /// </summary>
        private const double MaxSmpVzdVoltage = 525;

        /// <summary>
        /// Модуль взаимодействия с ПО «Барс».
        /// </summary>
        private readonly IRastrAdapter _rastrAdapter;

        /// <summary>
        /// Репозиторий БД.
        /// </summary>
        private readonly IModelDataRepository _repository;

        /// <summary>
        /// Модуль взаимодействия с ОИК «СК-11».
        /// </summary>
        private readonly ICkModel _ckModel;

        /// <summary>
        /// Модуль чтения файла smp_smzu.csv.
        /// </summary>
        private readonly ISmpSmzuCsvReader _smpSmzuReader;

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
        /// Создает сервис загрузки данных.
        /// </summary>
        /// <param name="rastrAdapter">
        /// Модуль взаимодействия с ПО «Барс».
        /// </param>
        /// <param name="repository">
        /// Репозиторий БД.
        /// </param>
        /// <param name="ckModel">
        /// Модуль взаимодействия с ОИК «СК-11».
        /// </param>
        /// <param name="smpSmzuReader">
        /// Модуль чтения файла smp_smzu.csv.
        /// </param>
        /// <param name="protocol">
        /// Протокол расчета.
        /// </param>
        /// <param name="observedObjects">
        /// Объекты МТ, значения которых считываются для форм просмотра
        /// режима.
        /// </param>
        public DataLoadService(IRastrAdapter rastrAdapter,
            IModelDataRepository repository, ICkModel ckModel,
            ISmpSmzuCsvReader smpSmzuReader, CalculationProtocol protocol,
            ObservedObjects observedObjects)
        {
            _rastrAdapter = rastrAdapter ?? throw new ArgumentNullException(
                nameof(rastrAdapter));
            _repository = repository ?? throw new ArgumentNullException(
                nameof(repository));
            _ckModel = ckModel ?? throw new ArgumentNullException(
                nameof(ckModel));
            _smpSmzuReader = smpSmzuReader ?? throw new ArgumentNullException(
                nameof(smpSmzuReader));
            _protocol = protocol ?? throw new ArgumentNullException(
                nameof(protocol));
            _observedObjects = observedObjects
                ?? throw new ArgumentNullException(nameof(observedObjects));
        }

        /// <summary>
        /// Загружает исходные данные для ввода режима по напряжению в
        /// допустимую область.
        /// </summary>
        /// <param name="megapointPath">
        /// Путь к файлу МТ (smzu_mega_act.mptsmz).
        /// </param>
        /// <param name="smpSmzuPath">
        /// Путь к файлу smp_smzu.csv.
        /// </param>
        /// <param name="smpVzdPath">
        /// Файл почасовых заданий напряжения; null — совместимость со старым
        /// вызовом.
        /// </param>
        /// <returns>
        /// Исходные данные сеанса.
        /// </returns>
        /// <exception cref="VrdoException">
        /// Ошибка загрузки; ошибка записана в протокол.
        /// </exception>
        public SessionData Load(string megapointPath, string smpSmzuPath,
            string? smpVzdPath = null)
        {
            ProtocolEntry group = _protocol.Add(ProtocolTag.Info,
                "Загрузка исходных данных", Path.GetFileName(megapointPath)
                + ", " + Path.GetFileName(smpSmzuPath) + (smpVzdPath == null
                ? string.Empty : ", " + Path.GetFileName(smpVzdPath)));
            try
            {
                _protocol.Add(ProtocolTag.Info,
                    "Проверка файлов исходных данных", null, group);
                SourceFileValidator.Validate(megapointPath,
                    SourceFileValidator.MegapointExtension);
                SourceFileValidator.Validate(smpSmzuPath,
                    SourceFileValidator.SmpSmzuExtension);
                if (smpVzdPath != null)
                {
                    SourceFileValidator.Validate(smpVzdPath,
                        SourceFileValidator.SmpSmzuExtension);
                }

                SmpSmzuDocument? smpVzdDocument =
                    smpVzdPath == null ? null : ReadSmpVzd(smpVzdPath, group);
                ReferenceData reference = ReadReferenceData(group);
                SmpSmzuDocument document = ReadSmpSmzu(smpSmzuPath, group);
                HashSet<(int DeviceId, int Hour)> fixedDeviceHours =
                    GetFixedDeviceHours(document, reference.Devices);
                MegapointData megapoint = ReadMegapoint(megapointPath,
                    reference, fixedDeviceHours, group);
                IReadOnlyList<ControlPoint> controlPoints =
                    _ckModel is IVoltageScheduleFallbackSource
                    ? ReadNominalVoltages(reference.ControlPoints)
                    : reference.ControlPoints;
                VoltageSchedule schedule =
                    ReadVoltageSchedule(controlPoints, group);
                SaveMegapointData(megapoint, group);
                SessionData session = new SessionData(megapointPath,
                    smpSmzuPath, document, reference.PowerSystems,
                    controlPoints, reference.Devices, schedule,
                    megapoint.Regime, megapoint.GeneratorNodes,
                    fixedDeviceHours, DateTime.Now, megapoint.Catalog,
                    smpVzdPath, smpVzdDocument);
                _protocol.Add(ProtocolTag.Info,
                    "Загрузка исходных данных завершена",
                    "Объектов: " + reference.ControlPoints.Count + "; СКРМ: "
                    + reference.Devices.Count, group);
                return session;
            }
            catch (VrdoException exception)
            {
                _protocol.Add(ProtocolTag.Error, exception.Message,
                    exception.Details, group);
                throw;
            }
        }

        /// <summary>
        /// Определяет часы, в которых состояние коммутируемых СКРМ задано в
        /// файле smp_smzu.csv.
        /// </summary>
        /// <param name="document">
        /// Содержимое файла smp_smzu.csv.
        /// </param>
        /// <param name="devices">
        /// Справочник СКРМ.
        /// </param>
        /// <returns>
        /// Пары «код СКРМ — час».
        /// </returns>
        internal static HashSet<(int DeviceId, int Hour)> GetFixedDeviceHours(
            SmpSmzuDocument document, IReadOnlyList<Device> devices)
        {
            Dictionary<int, Device> reactors = new Dictionary<int, Device>();
            foreach (Device device in devices.Where(item =>
                item.Type == DeviceType.Switched))
            {
                reactors[device.Number] = device;
            }

            HashSet<(int DeviceId, int Hour)> result =
                new HashSet<(int DeviceId, int Hour)>();
            foreach (SmpSmzuRecord record in document.Records.Where(item =>
                item.Type == SmpSmzuRecordType.Reactor))
            {
                Device? device;
                if (!reactors.TryGetValue(record.Address1, out device))
                {
                    continue;
                }

                int startHour = Math.Max(1, record.StartHour);
                int endHour = Math.Min(RegimeSnapshot.HourCount,
                    record.EndHour);
                for (int hour = startHour; hour <= endHour; hour++)
                {
                    result.Add((device.Id, hour));
                }
            }

            return result;
        }

        /// <summary>
        /// Проверяет задания smp_vzd.csv и сохраняет напряжения до 525 кВ.
        /// </summary>
        /// <param name="path">
        /// Путь к файлу.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Документ с командами 01, включая интервалы часов.
        /// </returns>
        private SmpSmzuDocument ReadSmpVzd(string path, ProtocolEntry group)
        {
            _protocol.Add(ProtocolTag.Info, "Начало чтения файла smp_vzd.csv",
                path, group);
            SmpSmzuDocument document;
            try
            {
                document = _smpSmzuReader.Read(path);
            }
            catch (Exception exception)when (!(exception is VrdoException))
            {
                throw new DataFileException(DataFileError.InvalidContent,
                    path, exception.Message, exception);
            }

            foreach (SmpSmzuRecord record in document.Records)
            {
                if (record.Type != SmpSmzuRecordType.NodeVoltage
                    || record.Address1 <= 0 || !record.Value1.HasValue
                    || !double.IsFinite(record.Value1.Value)
                    || record.Value1.Value <= 0 || record.Address2 != 0
                    || record.Address3 != 0)
                {
                    throw new DataFileException(DataFileError.InvalidContent,
                        path, "строка " + record.LineNumber
                        + (": ожидается команда 01 с положительным номером "
                        + "узла") + (
                        " и положительным заданным напряжением; адреса 2 "
                        + "и 3 должны быть нулевыми"));
                }
            }

            document = LimitSmpVzdVoltage(path, document, group);
            _protocol.Add(ProtocolTag.Info,
                "Окончание чтения файла smp_vzd.csv",
                "записей: " + document.Records.Count + "; узлов: "
                + document.Records.Select(record =>
                record.Address1).Distinct().Count()
                + ("; управляемые СКРМ исключаются только "
                + "в часы действия записей"), group);
            return document;
        }

        /// <summary>
        /// Заменяет задания выше 525 кВ и сохраняет исходный smp_vzd.csv.
        /// Кодировка, переводы строк и остальные поля не изменяются.
        /// </summary>
        /// <param name="path">
        /// Путь к проверенному файлу заданий напряжения.
        /// </param>
        /// <param name="document">
        /// Проверенные записи исходного файла.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Документ с сохраненными значениями напряжения.
        /// </returns>
        /// <exception cref="DataFileException">
        /// Исправленный файл не удалось сохранить или прочитать.
        /// </exception>
        private SmpSmzuDocument LimitSmpVzdVoltage(string path,
            SmpSmzuDocument document, ProtocolEntry group)
        {
            List<SmpSmzuRecord> records = document.Records.Where(record =>
                record.Value1 > MaxSmpVzdVoltage).ToList();
            if (records.Count == 0)
            {
                return document;
            }

            try
            {
                string text = File.ReadAllText(path, document.Encoding);
                string[] lines = Regex.Split(text, "(\r?\n)");
                foreach (SmpSmzuRecord record in records)
                {
                    int index = (record.LineNumber - 1) * 2;
                    string[] fields = lines[index].Split(';');
                    fields[6] = fields[6].Replace(fields[6].Trim(), "525");
                    lines[index] = string.Join(";", fields);
                }

                SaveSmpVzd(path, string.Concat(lines), document.Encoding);
                document = _smpSmzuReader.Read(path);
            }
            catch (Exception exception)when (exception is IOException
                || exception is UnauthorizedAccessException)
            {
                throw new DataFileException(DataFileError.AccessDenied, path,
                    "Не удалось сохранить задания напряжения до 525 кВ: "
                    + exception.Message, exception);
            }

            _protocol.Add(ProtocolTag.Info,
                "Задания smp_vzd.csv выше 525 кВ заменены на 525 кВ",
                "исправлено записей: " + records.Count + "; файл: " + path,
                group);
            return document;
        }

        /// <summary>
        /// Заменяет исходный CSV только после полной записи нового файла.
        /// Временный файл удаляется и при ошибке сохранения.
        /// </summary>
        /// <param name="path">
        /// Путь к исходному smp_vzd.csv.
        /// </param>
        /// <param name="text">
        /// Исправленное содержимое файла.
        /// </param>
        /// <param name="encoding">
        /// Исходная кодировка, включая наличие метки UTF-8.
        /// </param>
        private static void SaveSmpVzd(string path, string text,
            Encoding encoding)
        {
            string temporaryPath = Path.GetFullPath(path) + "."
                + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, text, encoding);
                File.Replace(temporaryPath, path, null);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        /// <summary>
        /// Считывает из БД справочные данные: энергосистемы, КП и СКРМ.
        /// </summary>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Справочные данные.
        /// </returns>
        private ReferenceData ReadReferenceData(ProtocolEntry group)
        {
            try
            {
                ReferenceData reference =
                    new ReferenceData(_repository.GetPowerSystems(),
                    _repository.GetControlPoints(), _repository.GetDevices());
                if (reference.ControlPoints.Count == 0)
                {
                    _protocol.Add(ProtocolTag.Warning,
                        "В базе данных нет контрольных пунктов",
                        "ввод режима выполняться не будет", group);
                }

                return reference;
            }
            catch (Exception exception)when (!(exception is VrdoException))
            {
                throw new VrdoException(DatabaseErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Дополняет КП номинальным напряжением его основного узла МТ.
        /// Текущее расчетное напряжение для определения класса не служит.
        /// </summary>
        /// <param name="controlPoints">
        /// Контрольные пункты, считанные из БД.
        /// </param>
        /// <returns>
        /// Те же КП с классом напряжения для резервных диапазонов.
        /// </returns>
        private IReadOnlyList<ControlPoint> ReadNominalVoltages(
            IReadOnlyList<ControlPoint> controlPoints)
        {
            return controlPoints.Select(cp => new ControlPoint(cp.Id,
                cp.PowerSystemId, cp.Name, cp.Nodes,
                cp.MainNode == null ? cp.NominalVoltage
                : _rastrAdapter.GetNodeState(cp.MainNode.Number)?
                .NominalVoltage ?? cp.NominalVoltage)).ToList();
        }

        /// <summary>
        /// Считывает файл smp_smzu.csv.
        /// </summary>
        /// <param name="path">
        /// Путь к файлу.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Содержимое файла.
        /// </returns>
        private SmpSmzuDocument ReadSmpSmzu(string path, ProtocolEntry group)
        {
            _protocol.Add(ProtocolTag.Info, "Начало чтения файла smp_smzu.csv"
                , path, group);
            SmpSmzuDocument document;
            try
            {
                document = _smpSmzuReader.Read(path);
            }
            catch (Exception exception)when (!(exception is VrdoException))
            {
                throw new DataFileException(DataFileError.InvalidContent,
                    path, exception.Message, exception);
            }

            int reactorRecordCount = document.Records.Count(record =>
                record.Type == SmpSmzuRecordType.Reactor);
            _protocol.Add(ProtocolTag.Info,
                "Окончание чтения файла smp_smzu.csv",
                "записей: " + document.Records.Count
                + "; записей о состоянии реакторов и БСК: "
                + reactorRecordCount, group);
            return document;
        }

        /// <summary>
        /// Считывает из МТ напряжения в узлах КП и режимы СКРМ по каждому
        /// часу.
        /// </summary>
        /// <param name="path">
        /// Путь к файлу МТ.
        /// </param>
        /// <param name="reference">
        /// Справочные данные.
        /// </param>
        /// <param name="fixedDeviceHours">
        /// Часы, в которых состояние СКРМ задано в файле smp_smzu.csv.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Данные МТ.
        /// </returns>
        private MegapointData ReadMegapoint(string path,
            ReferenceData reference,
            HashSet<(int DeviceId, int Hour)> fixedDeviceHours,
            ProtocolEntry group)
        {
            _protocol.Add(ProtocolTag.Info, "Начало чтения МТ", path, group);
            try
            {
                _rastrAdapter.Open(path);
                MegapointCatalog catalog = _rastrAdapter.ReadCatalog();
                RegimeSnapshot regime = new RegimeSnapshot();
                Dictionary<int, int> generatorNodes =
                    new Dictionary<int, int>();
                ProtocolEntry? failedHoursGroup = null;
                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    if (!_rastrAdapter.SelectHour(hour))
                    {
                        _protocol.AddGrouped(ref failedHoursGroup,
                            ProtocolTag.Warning,
                            "Расчет режима МТ не сошелся", "Час " + hour,
                            ("значения напряжений часа могут быть "
                            + "недостоверны"), group);
                    }

                    if (hour == 1)
                    {
                        CheckMegapointObjects(reference, generatorNodes,
                            group);
                    }

                    RegimeReader.ReadHour(_rastrAdapter, hour,
                        reference.ControlPoints, reference.Devices,
                        fixedDeviceHours, _observedObjects, regime);
                }

                _protocol.Add(ProtocolTag.Info, "Окончание чтения МТ",
                    "часов: " + RegimeSnapshot.HourCount
                    + "; значений напряжения: " + regime.Voltages.Count
                    + "; режимов СКРМ: " + regime.Modes.Count, group);
                return new MegapointData(regime, generatorNodes, catalog);
            }
            catch (Exception exception)when (!(exception is VrdoException))
            {
                throw new VrdoException(BarsErrorMessage, exception.Message,
                    exception);
            }
        }

        /// <summary>
        /// Проверяет наличие узлов КП и СКРМ в МТ и считывает узлы
        /// подключения генераторов.
        /// </summary>
        /// <param name="reference">
        /// Справочные данные.
        /// </param>
        /// <param name="generatorNodes">
        /// Узлы подключения генераторов по коду СКРМ.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        private void CheckMegapointObjects(ReferenceData reference,
            Dictionary<int, int> generatorNodes, ProtocolEntry group)
        {
            ProtocolEntry? missingMainNodeGroup = null;
            ProtocolEntry? missingNodeGroup = null;
            ProtocolEntry? missingDeviceGroup = null;
            foreach (ControlPoint controlPoint in reference.ControlPoints)
            {
                if (controlPoint.MainNode == null)
                {
                    _protocol.AddGrouped(ref missingMainNodeGroup,
                        ProtocolTag.Warning, "Не задан основной узел КП",
                        controlPoint.Name, "КП не участвует в расчете",
                        group);
                }

                foreach (ControlPointNode node in controlPoint.Nodes)
                {
                    if (_rastrAdapter.GetNodeVoltage(node.Number) == null)
                    {
                        _protocol.AddGrouped(ref missingNodeGroup,
                            ProtocolTag.Warning,
                            "Узел КП не найден в МТ или отключен",
                            controlPoint.Name, "узел " + node.Number, group);
                    }
                }
            }

            foreach (Device device in reference.Devices)
            {
                bool isFound;
                switch (device.Type)
                {
                    case DeviceType.Controlled:
                        isFound = _rastrAdapter.GetControlledDevice(
                            device.Number) != null;
                        break;
                    case DeviceType.Switched:
                        isFound = _rastrAdapter.GetSwitchedDevice(
                            device.Number) != null;
                        break;
                    default:
                        isFound = ReadGenerator(device, generatorNodes);
                        break;
                }

                if (!isFound)
                {
                    _protocol.AddGrouped(ref missingDeviceGroup,
                        ProtocolTag.Warning, "СКРМ не найдено в МТ",
                        device.ToString(), null, group);
                }
            }
        }

        /// <summary>
        /// Считывает узел подключения генератора.
        /// </summary>
        /// <param name="device">
        /// СКРМ генератора.
        /// </param>
        /// <param name="generatorNodes">
        /// Узлы подключения генераторов по коду СКРМ.
        /// </param>
        /// <returns>
        /// <c>true</c> , если генератор найден в МТ.
        /// </returns>
        private bool ReadGenerator(Device device,
            Dictionary<int, int> generatorNodes)
        {
            GeneratorState? generator = _rastrAdapter.GetGenerator(
                device.Number);
            if (generator == null)
            {
                return false;
            }

            generatorNodes[device.Id] = generator.NodeNumber;
            return true;
        }

        /// <summary>
        /// Получает графики из ОИК «СК-11». Public API дополняется
        /// последними границами БД, затем диапазонами по классу узла МТ.
        /// Данные резервов не сохраняются как новый ответ Public API.
        /// </summary>
        /// <param name="controlPoints">
        /// КП.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        /// <returns>
        /// Графики напряжений в КП.
        /// </returns>
        private VoltageSchedule ReadVoltageSchedule(
            IReadOnlyList<ControlPoint> controlPoints, ProtocolEntry group)
        {
            DateTime date;
            bool requiresDate = _ckModel is IDatedCkModel;
            try
            {
                date = _ckModel is IDatedCkModel dated
                    ? dated.GetScheduleDate() : DateTime.Today;
            }
            catch (Exception exception)
            {
                throw new VrdoException("Не определена дата графиков ПДГ",
                    exception.Message, exception);
            }

            _protocol.Add(ProtocolTag.Info,
                "Запрос границ графиков напряжений в КП", _ckModel.SourceName,
                group);
            IReadOnlyList<VoltageBounds>? received = null;
            try
            {
                received = _ckModel.GetVoltageSchedule(controlPoints, date);
                if (requiresDate && received.Any(item => item.ScheduleDate
                    != date.Date))
                {
                    throw new InvalidDataException(
                        "Дата полученных границ отличается от суток ПДГ.");
                }
            }
            catch (Exception exception)
            {
                received = null;
                _protocol.Add(ProtocolTag.Warning, ScheduleNotUpdatedMessage,
                    exception.Message, group);
            }

            if (_ckModel is IVoltageScheduleFallbackSource)
            {
                return ReadFallbackSchedule(controlPoints, date, received,
                    group);
            }

            IReadOnlyList<VoltageBounds> bounds;
            try
            {
                if (received != null)
                {
                    _repository.SaveVoltageSchedule(received);
                    bounds = received;
                    _protocol.Add(ProtocolTag.Info,
                        ("Границы графиков напряжений получены и "
                        + "сохранены в БД"), _ckModel.SourceName + "; КП: "
                        + controlPoints.Count, group);
                }
                else
                {
                    bounds = _repository.GetVoltageSchedule();
                    if (requiresDate)
                    {
                        bounds = bounds.Where(item => item.ScheduleDate
                            == date.Date).ToList();
                    }

                    string receivedAt =
                        bounds.Count == 0 ? "сохраненных границ нет"
                        : "получены " + bounds.Max(item =>
                        item.ReceivedAt).ToString("dd.MM.yyyy HH:mm:ss");
                    _protocol.Add(ProtocolTag.Info,
                        "Использованы границы графиков, сохраненные в БД",
                        receivedAt, group);
                }
            }
            catch (Exception exception)
            {
                throw new VrdoException(DatabaseErrorMessage,
                    exception.Message, exception);
            }

            VoltageSchedule schedule = new VoltageSchedule(bounds);
            if (requiresDate && !controlPoints.Any(cp =>
                schedule.IsComplete(cp.Id, RegimeSnapshot.HourCount)))
            {
                throw new VrdoException(
                    "Нет полных графиков напряжения для суток ПДГ",
                    date.ToString("dd.MM.yyyy")
                    + "; проверьте доступ API, соответствие КП и календарь.");
            }

            ProtocolEntry? missingScheduleGroup = null;
            foreach (ControlPoint controlPoint in controlPoints)
            {
                if (!schedule.IsComplete(controlPoint.Id,
                    RegimeSnapshot.HourCount))
                {
                    _protocol.AddGrouped(ref missingScheduleGroup,
                        ProtocolTag.Warning,
                        "Не задан график напряжения КП", controlPoint.Name,
                        "КП не участвует в расчете", group);
                }
            }

            return schedule;
        }

        /// <summary>
        /// Дополняет ответ API последними границами БД и классом напряжения.
        /// </summary>
        /// <param name="controlPoints">Объекты расчета.</param>
        /// <param name="date">Дата ПДГ.</param>
        /// <param name="received">Полученные границы API.</param>
        /// <param name="group">Родительская запись протокола.</param>
        /// <returns>Объединенный почасовой график.</returns>
        private VoltageSchedule ReadFallbackSchedule(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date,
            IReadOnlyList<VoltageBounds>? received, ProtocolEntry group)
        {
            try
            {
                IReadOnlyList<VoltageBounds> saved =
                    _repository.GetVoltageSchedule();
                IReadOnlyList<VoltageBounds> current = received
                    ?? Array.Empty<VoltageBounds>();
                IReadOnlyList<VoltageBounds> combined =
                    new VoltageScheduleFallback(_protocol).Merge(
                    controlPoints, date, current, saved, group);
                if (current.Count > 0)
                {
                    _repository.SaveVoltageSchedule(current);
                }

                var mergedSchedule = new VoltageSchedule(combined);
                if (controlPoints.Count > 0 && !controlPoints.Any(cp =>
                    mergedSchedule.IsComplete(cp.Id,
                        RegimeSnapshot.HourCount)))
                {
                    throw new VrdoException(
                        "Не определены границы напряжения КП",
                        "Нет полного графика API/БД и не определен "
                        + "поддерживаемый класс напряжения узлов.");
                }

                return mergedSchedule;
            }
            catch (Exception exception) when (exception is not
                VrdoException)
            {
                throw new VrdoException(DatabaseErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Сохраняет данные МТ в БД.
        /// </summary>
        /// <param name="megapoint">
        /// Данные МТ.
        /// </param>
        /// <param name="group">
        /// Запись протокола о загрузке.
        /// </param>
        private void SaveMegapointData(MegapointData megapoint,
            ProtocolEntry group)
        {
            try
            {
                IReadOnlyList<NodeVoltage> voltages =
                    megapoint.Regime.Voltages;
                IReadOnlyList<DeviceMode> modes = megapoint.Regime.Modes;
                _repository.SaveRegime(voltages, modes);
                _protocol.Add(ProtocolTag.Info, "Данные МТ сохранены в БД",
                    "напряжений: " + voltages.Count + "; режимов СКРМ: "
                    + modes.Count, group);
            }
            catch (Exception exception)
            {
                throw new VrdoException(DatabaseErrorMessage,
                    exception.Message, exception);
            }
        }

        /// <summary>
        /// Справочные данные БД.
        /// </summary>
        private sealed class ReferenceData
        {
            /// <summary>
            /// Создает справочные данные.
            /// </summary>
            /// <param name="powerSystems">
            /// Энергосистемы.
            /// </param>
            /// <param name="controlPoints">
            /// КП.
            /// </param>
            /// <param name="devices">
            /// СКРМ.
            /// </param>
            public ReferenceData(IReadOnlyList<PowerSystem> powerSystems,
                IReadOnlyList<ControlPoint> controlPoints,
                IReadOnlyList<Device> devices)
            {
                PowerSystems = powerSystems;
                ControlPoints = controlPoints;
                Devices = devices;
            }

            /// <summary>
            /// Энергосистемы.
            /// </summary>
            public IReadOnlyList<PowerSystem> PowerSystems { get; }

            /// <summary>
            /// КП.
            /// </summary>
            public IReadOnlyList<ControlPoint> ControlPoints { get; }

            /// <summary>
            /// СКРМ.
            /// </summary>
            public IReadOnlyList<Device> Devices { get; }
        }

        /// <summary>
        /// Данные, считанные из МТ.
        /// </summary>
        private sealed class MegapointData
        {
            /// <summary>
            /// Создает данные МТ.
            /// </summary>
            /// <param name="regime">
            /// Режим по часам.
            /// </param>
            /// <param name="generatorNodes">
            /// Узлы подключения генераторов.
            /// </param>
            /// <param name="catalog">
            /// Перечень объектов МТ
            /// </param>
            public MegapointData(RegimeSnapshot regime,
                IReadOnlyDictionary<int, int> generatorNodes,
                MegapointCatalog catalog)
            {
                Regime = regime;
                GeneratorNodes = generatorNodes;
                Catalog = catalog;
            }

            /// <summary>
            /// Режим по часам.
            /// </summary>
            public RegimeSnapshot Regime { get; }

            /// <summary>
            /// Узлы подключения генераторов по коду СКРМ.
            /// </summary>
            public IReadOnlyDictionary<int, int> GeneratorNodes { get; }

            /// <summary>
            /// Перечень объектов МТ
            /// </summary>
            public MegapointCatalog Catalog { get; }
        }
    }
}
