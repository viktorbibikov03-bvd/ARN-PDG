using System.Collections.Generic;

using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Итоговая актуализация открытой МТ и чтение результата без нового
    /// расчета УР.
    /// </summary>
    public interface IFinalActualizationAdapter
    {
        /// <summary>
        /// Добавляет исходные команды, накладывает принятые воздействия ВРДО
        /// и вызывает Actualize(1,24,0,0).
        /// </summary>
        /// <param name="topology">
        /// Исходные команды smp_smzu.csv.
        /// </param>
        /// <param name="voltages">
        /// Почасовые задания smp_vzd.csv.
        /// </param>
        /// <param name="changes">
        /// Принятые изменения параметров за все часы ВРДО.
        /// </param>
        void Actualize(SmpSmzuDocument topology, SmpSmzuDocument? voltages,
            IReadOnlyList<SmpSmzuRecord> changes);

        /// <summary>
        /// Читает сохраненную точку через ReadPnt(hour,0), без вызова RgmMpt
        /// или rgm.
        /// </summary>
        /// <param name="hour">
        /// Час суток.
        /// </param>
        /// <returns>
        /// Признак успешного чтения.
        /// </returns>
        bool ReadSavedHour(int hour);
    }
}
