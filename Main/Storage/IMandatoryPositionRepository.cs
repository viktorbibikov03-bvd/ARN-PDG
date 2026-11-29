using System.Collections.Generic;

using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Storage
{
    /// <summary>
    /// Постоянные настройки обязательных положений СКРМ.
    /// </summary>
    public interface IMandatoryPositionRepository
    {
        /// <summary>
        /// Возвращает заданные положения из Device_mode.position_dev.
        /// </summary>
        /// <returns>
        /// Положения по идентификатору устройства; незаданные значения не
        /// включаются.
        /// </returns>
        IReadOnlyDictionary<int, MandatoryPosition> GetMandatoryPositions();

        /// <summary>
        /// Сохраняет глобальные положения во всех 24 часах; отсутствующие в
        /// списке снимаются.
        /// </summary>
        /// <param name="positions">
        /// Код СКРМ и положение.
        /// </param>
        void SaveMandatoryPositions(
            IReadOnlyDictionary<int, MandatoryPosition> positions);
    }
}
