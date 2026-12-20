using System;
using System.Linq;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Storage;
using VrdoPdg.View.Layout;

namespace VrdoPdg.View
{
    /// <summary>
    /// Согласованное сохранение основного узла в БД и схеме таблиц JSON.
    /// Каталоги, резервные копии и диагностические файлы не создаются
    /// </summary>
    internal sealed class ControlPointNodeService
    {
        /// <summary>
        /// Репозиторий справочников системы
        /// </summary>
        private readonly IModelDataRepository _repository;

        /// <summary>
        /// Хранилище схемы таблиц
        /// </summary>
        private readonly IHourlyLayoutStorage _layoutStorage;

        /// <summary>
        /// Протокол сообщений интерфейса
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Создает сервис сохранения узла КП
        /// </summary>
        /// <param name="repository">Репозиторий с поддержкой смены узла</param>
        /// <param name="layoutStorage">Хранилище схемы таблиц</param>
        /// <param name="protocol">Протокол текущего сеанса</param>
        public ControlPointNodeService(IModelDataRepository repository,
            IHourlyLayoutStorage layoutStorage, CalculationProtocol protocol)
        {
            _repository = repository
                ?? throw new ArgumentNullException(nameof(repository));
            _layoutStorage = layoutStorage
                ?? throw new ArgumentNullException(nameof(layoutStorage));
            _protocol = protocol
                ?? throw new ArgumentNullException(nameof(protocol));
        }

        /// <summary>
        /// Сохраняет новый узел. При сбое JSON отменяется транзакция БД,
        /// при сбое фиксации БД восстанавливаются прежние байты JSON
        /// </summary>
        /// <param name="controlPointId">Идентификатор выбранного КП</param>
        /// <param name="nodeNumber">Новый положительный номер узла</param>
        /// <param name="catalog">Каталог МТ или null, если МТ не открыта</param>
        /// <returns>Обновленные данные КП и схема таблиц</returns>
        public (ControlPoint Point, HourlyLayout Layout) Save(
            int controlPointId, int nodeNumber, MegapointCatalog? catalog)
        {
            if (nodeNumber <= 0)
            {
                throw new VrdoException(
                    "Некорректный номер узла",
                    "Введите целое число больше 0");
            }

            if (catalog != null && catalog.GetNodeName(nodeNumber) == null)
            {
                throw new VrdoException(
                    "Узел отсутствует в загруженной МТ",
                    "Номер узла: " + nodeNumber);
            }

            var systems = _repository.GetPowerSystems()
                .ToDictionary(system => system.Id, system => system.Name);
            HourlyLayout? layout = null;
            ControlPoint point = _layoutStorage.UpdateMainNode(systems,
                saveLayout => _repository.SaveMainNode(
                    controlPointId, nodeNumber, saveLayout),
                text => layout = HourlyLayout.Parse(text));

            _protocol.Add(
                ProtocolTag.Info, "Основной узел КП сохранен", point.Name +
                "; узел " + nodeNumber);

            return (point, layout!);
        }
    }
}
