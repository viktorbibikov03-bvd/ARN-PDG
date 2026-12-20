using System;
using System.Collections.Generic;
using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Storage
{
    /// <summary>
    /// Хранилище схемы таблиц с восстановлением файла при ошибке изменения
    /// основного узла КП
    /// </summary>
    public interface IHourlyLayoutStorage
    {
        /// <summary>Читает текст существующей схемы таблиц</summary>
        /// <returns>Содержимое схемы</returns>
        string Read();

        /// <summary>
        /// Держит файл открытым на время операции БД. Сохранение JSON
        /// вызывается внутри updateNode до фиксации БД; при ошибке операции
        /// восстанавливаются прежние байты файла
        /// </summary>
        /// <param name="systems">Имена энергосистем
        /// по идентификаторам</param>
        /// <param name="updateNode">Прикладная операция смены узла,
        /// получающая обратный вызов сохранения схемы</param>
        /// <param name="validateLayout">Проверка исходной и новой схемы
        /// средствами потребителя до записи файла</param>
        /// <returns>КП после успешного сохранения</returns>
        ControlPoint UpdateMainNode(IReadOnlyDictionary<int, string> systems,
            Func<Action<ControlPoint, ControlPoint>, ControlPoint> updateNode,
            Action<string> validateLayout);
    }
}
