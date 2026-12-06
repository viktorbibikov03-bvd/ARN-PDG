using System;
using System.IO;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Проверка наличия, доступности и формата файлов исходных данных.
    /// </summary>
    public static class SourceFileValidator
    {
        /// <summary>
        /// Расширение файла МТ в формате СМЗУ.
        /// </summary>
        public const string MegapointExtension = ".mptsmz";

        /// <summary>
        /// Расширение файла топологии smp_smzu.csv.
        /// </summary>
        public const string SmpSmzuExtension = ".csv";

        /// <summary>
        /// Находит smp_vzd.csv в каталоге даты СМЗУ, прочитанной при
        /// подтверждении загрузки.
        /// </summary>
        /// <param name="filesDirectory">
        /// Каталог FilesRegim ПО Барс-МДП.
        /// </param>
        /// <param name="dateFilePath">
        /// Файл tDATE_smzu.txt с именем каталога суток в первой строке.
        /// </param>
        /// <returns>
        /// Проверенный путь к файлу заданий напряжения.
        /// </returns>
        /// <exception cref="DataFileException">
        /// Файл даты или заданий недоступен либо дата не задает каталог.
        /// </exception>
        public static string GetSmpVzdPath(string filesDirectory,
            string dateFilePath)
        {
            Validate(dateFilePath, ".txt");
            string date;
            try
            {
                using (StreamReader reader = new StreamReader(dateFilePath))
                {
                    date = (reader.ReadLine() ?? string.Empty).Trim();
                }
            }
            catch (Exception exception) when (exception is IOException
                || exception is UnauthorizedAccessException)
            {
                throw new DataFileException(DataFileError.AccessDenied,
                    dateFilePath, exception.Message, exception);
            }

            if (date.Length == 0 || date == "." || date == ".."
                || date.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || date.IndexOfAny("\\/:\"<>|?*".ToCharArray()) >= 0)
            {
                throw new DataFileException(DataFileError.InvalidContent,
                    dateFilePath, "первая строка должна содержать имя "
                    + "каталога даты СМЗУ внутри FilesRegim");
            }

            string path = Path.Combine(filesDirectory, date, "smp_vzd.csv");
            Validate(path, SmpSmzuExtension);
            return path;
        }

        /// <summary>
        /// Проверяет файл исходных данных.
        /// </summary>
        /// <param name="path">
        /// Путь к файлу.
        /// </param>
        /// <param name="expectedExtension">
        /// Ожидаемое расширение файла.
        /// </param>
        /// <exception cref="DataFileException">
        /// Файл не прошел проверку.
        /// </exception>
        public static void Validate(string path, string expectedExtension)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new DataFileException(DataFileError.NotFound,
                    string.Empty, "путь к файлу не задан");
            }

            string extension = Path.GetExtension(path);
            if (!string.Equals(extension, expectedExtension,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new DataFileException(DataFileError.UnknownFormat, path,
                    "ожидается файл с расширением " + expectedExtension);
            }

            if (!File.Exists(path))
            {
                throw new DataFileException(DataFileError.NotFound, path,
                    null);
            }

            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite))
                {
                }
            }
            catch (Exception exception)when (
                exception is UnauthorizedAccessException
                || exception is IOException)
            {
                throw new DataFileException(DataFileError.AccessDenied, path,
                    exception.Message, exception);
            }
        }
    }
}
