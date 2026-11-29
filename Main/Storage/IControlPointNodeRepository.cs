using System;

using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Storage
{
    /// <summary>
    /// Изменение основного узла КП в транзакции с сохранением схемы таблицы.
    /// </summary>
    public interface IControlPointNodeRepository
    {
        /// <summary>
        /// Заменяет основной узел КП, удаляя прежний основной из Node.
        /// Существующие дополнительные узлы остаются без изменений.
        /// При ошибке обратного вызова транзакция БД отменяется.
        /// </summary>
        /// <remarks>
        /// Связанные записи Node_voltage прежнего узла удаляются по
        /// внешнему ключу ON DELETE CASCADE в той же транзакции.
        /// </remarks>
        /// <param name="controlPointId">Идентификатор КП в БД.</param>
        /// <param name="nodeNumber">Номер нового основного узла.</param>
        /// <param name="saveLayout">
        /// Сохранение JSON до фиксации БД; получает прежний и новый КП.
        /// </param>
        /// <returns>КП с обновленным основным узлом.</returns>
        ControlPoint SaveMainNode(
            int controlPointId,
            int nodeNumber,
            Action<ControlPoint, ControlPoint> saveLayout);
    }
}
