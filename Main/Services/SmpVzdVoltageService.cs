using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Сохраняет принятое задание генератора в существующем smp_vzd.csv.
    /// Меняет только его узел и час, сохраняя остальные поля и кодировку
    /// </summary>
    internal static class SmpVzdVoltageService
    {
        /// <summary>
        /// Обновляет все действующие записи узла в заданном часе.
        /// Интервалы разделяются, чтобы сохранить задания остальных часов
        /// </summary>
        /// <param name="session">Сеанс с загруженным smp_vzd.csv</param>
        /// <param name="nodeNumber">Узел подключения генератора</param>
        /// <param name="hour">Час принятого воздействия от 1 до 24</param>
        /// <param name="voltage">Принятое заданное напряжение, кВ</param>
        /// <returns>Признак сохранения измененного файла</returns>
        /// <exception cref="DataFileException">Файл изменен вне системы,
        /// недоступен или задание некорректно</exception>
        public static bool Save(SessionData session, int nodeNumber,
            int hour, double voltage)
        {
            SmpSmzuDocument? source = session.SmpVzdDocument;

            if (source == null || !session.IsSmpVzdNodeFixed(nodeNumber, hour))
            {
                return false;
            }

            string path = session.SmpVzdPath ?? string.Empty;

            if (path.Length == 0)
            {
                throw new DataFileException(DataFileError.NotFound, path,
                    "Не указан путь к загруженному smp_vzd.csv");
            }

            if (!double.IsFinite(voltage) || voltage <= 0)
            {
                throw new DataFileException(DataFileError.InvalidContent,
                    path, "Некорректное задание напряжения генератора");
            }

            try
            {
                string text = File.ReadAllText(path, source.Encoding);
                string[] original = Regex.Split(text, "(\r?\n)");
                List<string> originalLines = GetLines(original);

                if (!originalLines.SequenceEqual(source.Lines))
                {
                    throw new DataFileException(DataFileError.InvalidContent,
                        path, "smp_vzd.csv изменен после загрузки. " +
                        "Повторно загрузите исходные данные.");
                }

                var byLine = source.Records.ToDictionary(
                    record => record.LineNumber);
                var parts = new List<string>();
                var records = new List<SmpSmzuRecord>();
                bool changed = false;

                for (int index = 0; index < original.Length; index += 2)
                {
                    string newline = index + 1 < original.Length
                        ? original[index + 1]
                        : string.Empty;

                    if (!byLine.TryGetValue(
                        index / 2 + 1, out SmpSmzuRecord? record))
                    {
                        parts.Add(original[index]);
                        parts.Add(newline);
                        continue;
                    }

                    bool matches = record.Type ==
                        SmpSmzuRecordType.NodeVoltage &&
                        record.Address1 == nodeNumber &&
                        record.StartHour <= hour && hour <= record.EndHour &&
                        record.Value1 != voltage;

                    if (!matches)
                    {
                        int lineNumber = parts.Count / 2 + 1;
                        records.Add(lineNumber == record.LineNumber
                            ? record
                            : new SmpSmzuRecord(record.TypeCode,
                                record.StartHour, record.EndHour,
                                record.Address1, record.Address2,
                                record.Address3, record.Value1, record.Value2,
                                record.Value3, lineNumber));

                        parts.Add(original[index]);
                        parts.Add(newline);
                        continue;
                    }

                    changed = true;
                    string[] fields = original[index].Split(';');
                    string divider = newline.Length == 0
                        ? source.NewLine
                        : newline;

                    if (record.StartHour < hour)
                    {
                        AddRecord(parts, records, fields, record,
                            record.StartHour, hour - 1, record.Value1,
                            divider, source.DecimalSeparator);
                    }

                    AddRecord(parts, records, fields, record, hour, hour,
                        voltage, hour < record.EndHour ? divider : newline,
                        source.DecimalSeparator);

                    if (hour < record.EndHour)
                    {
                        AddRecord(parts, records, fields, record, hour + 1,
                            record.EndHour, record.Value1, newline,
                            source.DecimalSeparator);
                    }
                }

                if (!changed)
                {
                    return false;
                }

                var document = new SmpSmzuDocument(GetLines(parts), records,
                    source.NewLine, source.Encoding,
                    source.DecimalSeparator);
                SaveFile(path, string.Concat(parts), source);
                session.SmpVzdDocument = document;
                return true;
            }
            catch (Exception exception)when (exception is IOException ||
                exception is UnauthorizedAccessException)
            {
                throw new DataFileException(DataFileError.AccessDenied, path,
                    "Не удалось сохранить задание генератора в smp_vzd.csv: "
                    + exception.Message, exception);
            }
        }

        /// <summary>
        /// Выделяет строки документа из чередующихся строк и их окончаний.
        /// Последний перевод строки не создает лишнюю строку документа
        /// </summary>
        /// <param name="parts">Строки и переводы строк файла</param>
        /// <returns>Строки в формате загруженного документа CSV</returns>
        private static List<string> GetLines(IReadOnlyList<string> parts)
        {
            List<string> lines = parts.Where((part, index) =>
                index % 2 == 0).ToList();

            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            return lines;
        }

        /// <summary>
        /// Добавляет часть исходной записи с новым интервалом или заданием.
        /// Приоритет, адреса и дополнительные значения остаются прежними
        /// </summary>
        /// <param name="parts">Строки формируемого файла с окончаниями</param>
        /// <param name="records">Записи с новыми номерами строк</param>
        /// <param name="fields">Исходные поля строки</param>
        /// <param name="source">Исходная запись файла</param>
        /// <param name="startHour">Первый час части интервала</param>
        /// <param name="endHour">Последний час части интервала</param>
        /// <param name="voltage">Задание напряжения части интервала</param>
        /// <param name="newline">Окончание добавляемой строки</param>
        /// <param name="separator">Десятичный разделитель файла</param>
        private static void AddRecord(List<string> parts,
            List<SmpSmzuRecord> records, string[] fields,
            SmpSmzuRecord source, int startHour, int endHour, double? voltage,
            string newline, char? separator)
        {
            string[] updated = (string[])fields.Clone();

            if (startHour != source.StartHour)
            {
                updated[1] = ReplaceValue(fields[1], startHour.ToString(
                    CultureInfo.InvariantCulture));
            }

            if (endHour != source.EndHour)
            {
                updated[2] = ReplaceValue(fields[2], endHour.ToString(
                    CultureInfo.InvariantCulture));
            }

            if (voltage.HasValue && voltage != source.Value1)
            {
                string value = voltage.Value.ToString("R",
                    CultureInfo.InvariantCulture);

                bool comma = fields[6].Contains(',') ||
                    !fields[6].Contains('.') && separator == ',';

                updated[6] = ReplaceValue(fields[6], comma
                    ? value.Replace('.', ',')
                    : value);
            }

            records.Add(new SmpSmzuRecord(source.TypeCode, startHour,
                endHour, source.Address1, source.Address2, source.Address3,
                voltage, source.Value2, source.Value3, parts.Count / 2 + 1));

            parts.Add(string.Join(";", updated));
            parts.Add(newline);
        }

        /// <summary>Заменяет число, сохраняя пробелы вокруг поля</summary>
        /// <param name="field">Поле с исходным числом</param>
        /// <param name="value">Новое текстовое значение</param>
        /// <returns>Поле с новым числом и исходными пробелами</returns>
        private static string ReplaceValue(string field, string value)
        {
            return field.Replace(field.Trim(), value);
        }

        /// <summary>
        /// Полностью записывает исправленный CSV и заменяет исходный файл.
        /// При ошибке исходный файл сохраняется, временный удаляется
        /// </summary>
        /// <param name="path">Путь к исходному smp_vzd.csv</param>
        /// <param name="text">Исправленное содержимое CSV</param>
        /// <param name="source">Документ с исходной кодировкой</param>
        private static void SaveFile(string path, string text,
            SmpSmzuDocument source)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
            {
                throw new UnauthorizedAccessException(
                    "smp_vzd.csv доступен только для чтения");
            }

            string temporaryPath = Path.GetFullPath(path) + "." +
                Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, text, source.Encoding);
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
    }
}
