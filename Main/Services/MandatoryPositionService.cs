using System;
using System.Collections.Generic;
using System.Linq;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Редактирование и применение обязательных состояний с приоритетом
    /// команд состояния CSV
    /// </summary>
    /// <remarks>
    /// Создает сервис
    /// </remarks>
    /// <param name="repository">Репозиторий</param>
    /// <param name="protocol">Протокол</param>
    public sealed class MandatoryPositionService(IModelDataRepository repository,
        CalculationProtocol protocol)
    {
        /// <summary>
        /// Репозиторий справочника устройств и обязательных состояний
        /// </summary>
        private readonly IModelDataRepository _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));

        /// <summary>
        /// Протокол уведомлений о сохранении и приоритете команд CSV
        /// </summary>
        private readonly CalculationProtocol _protocol = protocol;

        /// <summary>
        /// Создает сопоставление по БД и загруженной МТ
        /// </summary>
        /// <param name="catalog">Каталог МТ</param>
        /// <returns>Сопоставление устройств по БД и
        /// доступному каталогу МТ</returns>
        public EfficiencyDeviceResolver CreateResolver(
            MegapointCatalog? catalog) => new(_repository.GetDevices(), catalog);

        /// <summary>
        /// Возвращает заданные обязательные состояния
        /// </summary>
        /// <returns>Настроенные состояния
        /// управляемых и коммутируемых СКРМ</returns>
        public IReadOnlyList<MandatoryPositionRow> GetRows()
        {
            var positions = _repository.GetMandatoryPositions();

            return [.. _repository.GetDevices().Where(d =>
                d.Type != DeviceType.Generator && positions.ContainsKey(
                    d.Id)).OrderBy(d => d.Type).ThenBy(d => d.Number).Select(
                        d => new MandatoryPositionRow(
                            d.Type, d.Number, positions[d.Id], d.Id))];
        }

        /// <summary>
        /// Проверяет и сохраняет таблицу
        /// </summary>
        /// <param name="rows">Строки</param>
        /// <param name="resolver">Сопоставление с МТ/БД</param>
        public void Save(IReadOnlyList<MandatoryPositionRow> rows,
            EfficiencyDeviceResolver resolver)
        {
            ArgumentNullException.ThrowIfNull(resolver);
            ArgumentNullException.ThrowIfNull(rows);

            foreach (var row in rows)
            {
                if (!Enum.IsDefined(row.Position) ||
                    (row.Type != DeviceType.Controlled &&
                        row.Type != DeviceType.Switched))
                {
                    throw new VrdoException("Состояния не сохранены",
                        "Недопустимый тип или состояние СКРМ");
                }
            }

            rows = [.. rows.Where(row => row.Position != MandatoryPosition.
                Unspecified)];
            var errors = new List<(int RowIndex, string Message)>();

            for (int i = 0; i < rows.Count; i++)
            {
                if ((rows[i].Type != DeviceType.Controlled &&
                    rows[i].Type != DeviceType.Switched) ||
                    !rows[i].Number.HasValue || rows[i].Number <= 0 ||
                    !Enum.IsDefined(rows[i].Position))
                {
                    errors.Add((i,
                        "Не заполнен тип, номер или состояние СКРМ"));
                }
            }

            var matches = resolver.Resolve([.. rows.Select(
                r => r.ToEfficiencyRow())], errors);

            if (errors.Count > 0)
            {
                throw new VrdoException("Состояния не сохранены",
                    string.Join("; ", errors.Select(e =>
                        "Строка " + (e.RowIndex + 1) + ": " + e.Message)));
            }

            var saved = new Dictionary<int, MandatoryPosition>();

            for (int i = 0; i < rows.Count; i++)
            {
                var match = matches[i]!;

                Device device = match.Device ?? _repository.AddDevice(
                    match.Type, match.Name, match.Number, match.SwitchedKind);
                saved.Add(device.Id, rows[i].Position);
            }

            _repository.SaveMandatoryPositions(saved);
            _protocol.Add(ProtocolTag.Info,
                "Обязательные состояния СКРМ сохранены", "задано: " +
                saved.Count(p =>
                    p.Value != MandatoryPosition.Unspecified) +
                    "; команды состояния smp_smzu.csv имеют приоритет");
        }

        /// <summary>
        /// Фиксирует правила для нового расчета, включая приоритет CSV по
        /// часам
        /// </summary>
        /// <param name="session">Исходные данные</param>
        /// <returns>Почасовые состояния с
        /// приоритетом исходных команд CSV</returns>
        public IReadOnlyList<MandatoryDeviceState> GetEffectiveStates(
            SessionData session)
        {
            ArgumentNullException.ThrowIfNull(session);

            IReadOnlyDictionary<int, MandatoryPosition> positions;

            try
            {
                positions = _repository.GetMandatoryPositions();
            }
            catch (VrdoException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new VrdoException(DataLoadService.DatabaseErrorMessage,
                    exception.Message, exception);
            }

            var result = new List<MandatoryDeviceState>();

            foreach (Device device in session.Devices.Where(d =>
                positions.ContainsKey(d.Id) &&
                positions[d.Id] != MandatoryPosition.Unspecified))
            {
                if (device.Type == DeviceType.Generator)
                {
                    throw new VrdoException(
                        "Недопустимый тип обязательного состояния",
                        device.ToString());
                }

                bool required = positions[device.Id] == MandatoryPosition.On;

                for (int hour = 1; hour <= 24; hour++)
                {
                    result.Add(ReadEffectiveState(session, device, hour, required));
                }
            }

            return result;
        }

        /// <summary>
        /// Разрешает команды CSV одного часа с приоритетом над положением БД
        /// </summary>
        private MandatoryDeviceState ReadEffectiveState(SessionData session,
            Device device, int hour, bool required)
        {
            var commands = session.SmpSmzuDocument.Records.Where(
                r => r.TypeCode == (device.Type == DeviceType.Switched
                    ? 20
                    : 0) && r.Address1 == device.Number &&
                        r.StartHour <= hour && r.EndHour >= hour).ToList();

            if (commands.Any(r => r.Value1 != 0 && r.Value1 != 1) ||
                commands.Select(r => r.Value1).Distinct().Count() > 1)
            {
                throw new VrdoException((
                    "Противоречивые команды состояния smp_smzu.csv"),
                    device + "; час " + hour);
            }

            bool fromCsv = commands.Count > 0;
            bool effective = fromCsv
                ? commands[0].Value1 == 1
                : required;

            if (fromCsv && effective != required)
            {
                _protocol.Add(ProtocolTag.Warning,
                    "Обязательное состояние уступает smp_smzu.csv",
                    device + "; час " + hour + "; применено " +
                    (effective
                        ? "Вкл"
                        : "Откл"));
            }

            return new MandatoryDeviceState(device, hour,
                effective, fromCsv);
        }
    }
}
