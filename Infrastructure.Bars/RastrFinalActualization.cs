using System;
using System.IO;

using ASTRALib;

using VrdoPdg.Model;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>
    /// Запускает штатный макрос Барс-МДП вместо отдельного Actualize.
    /// </summary>
    internal static class RastrFinalActualization
    {
        /// <summary>
        /// Имя поставляемого макроса без открытия файла Анализ.xlsx.
        /// </summary>
        internal const string MacroFileName = "Актуализация МТ ВРДО.rbs";

        /// <summary>
        /// Проверяет файлы, записывает CSV и синхронно выполняет макрос.
        /// </summary>
        /// <param name="rastr">
        /// Объект Барс из рабочего STA-потока приложения.
        /// </param>
        /// <param name="topologyPath">
        /// Загруженный рабочий smp_smzu.csv.
        /// </param>
        /// <param name="voltagePath">
        /// Загруженный smp_vzd.csv или null при его отсутствии.
        /// </param>
        /// <param name="writeTopology">
        /// Сохраняет команды ВРДО после проверки всех входных путей.
        /// </param>
        /// <returns>
        /// Путь к новой МТ, сохраненной макросом после актуализации.
        /// </returns>
        internal static string Run(IRastr rastr, string topologyPath,
            string? voltagePath, Action<string> writeTopology)
        {
            string macroPath = Path.Combine(AppContext.BaseDirectory,
                "Macro", MacroFileName);
            return RunFile(rastr, macroPath, topologyPath, voltagePath,
                writeTopology);
        }

        /// <summary>
        /// Выполняет указанный файл макроса и восстанавливает CSV при
        /// ошибке его запуска или отсутствии нового результата.
        /// </summary>
        /// <param name="rastr">
        /// Объект Барс из рабочего STA-потока.
        /// </param>
        /// <param name="macroPath">
        /// Полный путь к файлу макроса.
        /// </param>
        /// <param name="topologyPath">
        /// Загруженный smp_smzu.csv.
        /// </param>
        /// <param name="voltagePath">
        /// Загруженный smp_vzd.csv или null при его отсутствии.
        /// </param>
        /// <param name="writeTopology">
        /// Записывает команды ВРДО в проверенный рабочий файл.
        /// </param>
        /// <returns>
        /// Путь к вновь сохраненному smzu_mega_act.mptsmz.
        /// </returns>
        internal static string RunFile(IRastr rastr, string macroPath,
            string topologyPath, string? voltagePath,
            Action<string> writeTopology)
        {
            ArgumentNullException.ThrowIfNull(writeTopology);
            ActualizationMacroFiles files =
                ActualizationMacroFiles.Read(macroPath);
            files.ValidateSelection(topologyPath, voltagePath);
            byte[] original = File.ReadAllBytes(files.TopologyPath);
            DateTime originalTime = File.GetLastWriteTimeUtc(
                files.TopologyPath);
            DateTime previousResult = File.GetLastWriteTimeUtc(
                files.MegapointPath);
            using var diagnostics =
                new RastrActualizationDiagnostics(rastr);
            try
            {
                writeTopology(files.TopologyPath);
                int previousLock = rastr.LockEvent;
                try
                {
                    rastr.ExecMacroPath(macroPath, string.Empty);
                }
                finally
                {
                    rastr.LockEvent = previousLock;
                }

                var result = new FileInfo(files.MegapointPath);
                if (!result.Exists || result.Length == 0
                    || result.LastWriteTimeUtc == previousResult)
                {
                    throw diagnostics.Failure(
                        "Макрос не сохранил новую итоговую МТ: "
                        + files.MegapointPath
                        + ". Старый файл не принят за результат.");
                }

                return files.MegapointPath;
            }
            catch (Exception exception)
            {
                try
                {
                    File.WriteAllBytes(files.TopologyPath, original);
                    File.SetLastWriteTimeUtc(files.TopologyPath,
                        originalTime);
                }
                catch (Exception restoreError)
                {
                    throw diagnostics.Failure(exception.Message
                        + Environment.NewLine
                        + "Не удалось восстановить исходный CSV: "
                        + files.TopologyPath + "; "
                        + restoreError.Message);
                }

                if (exception is OperationCanceledException
                    || exception is VrdoException)
                {
                    throw;
                }

                throw diagnostics.Failure("Макрос: " + macroPath
                    + Environment.NewLine + exception.Message);
            }
        }
    }
}
