using System;

namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Итоговая актуализация открытой МТ и чтение результата без нового
    /// расчета УР.
    /// </summary>
    public interface IFinalActualizationAdapter
    {
        /// <summary>
        /// Проверяет рабочие файлы, сохраняет команды ВРДО и запускает
        /// макрос актуализации через ASTRALib в текущем STA-потоке.
        /// </summary>
        /// <param name="topologyPath">
        /// Загруженный smp_smzu.csv из рабочего каталога макроса.
        /// </param>
        /// <param name="voltagePath">
        /// Загруженный smp_vzd.csv или null, если файл отсутствует.
        /// </param>
        /// <param name="writeTopology">
        /// Записывает исходные команды и воздействия ВРДО по переданному
        /// пути. Вызывается после проверки входных файлов макроса.
        /// </param>
        /// <returns>
        /// Путь к МТ, сохраненной успешно завершенным макросом.
        /// </returns>
        string RunActualizationMacro(string topologyPath,
            string? voltagePath, Action<string> writeTopology);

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
