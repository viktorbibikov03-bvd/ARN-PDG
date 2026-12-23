using System.Collections.Generic;
using System.Text;

namespace VrdoPdg.Model.SmpSmzu
{
    /// <summary>
    /// Содержимое файла smp_smzu.csv: исходные строки и разобранные записи
    /// </summary>
    /// <remarks>
    /// Создает содержимое файла smp_smzu.csv
    /// </remarks>
    /// <param name="lines">Исходные строки файла без
    /// символов перевода строки</param>
    /// <param name="records">Разобранные записи</param>
    /// <param name="newLine">Последовательность перевода строки,
    /// используемая в файле</param>
    /// <param name="encoding">Кодировка файла</param>
    /// <param name="decimalSeparator">Десятичный разделитель значений;
    /// <c>null</c>, если не определен</param>
    public sealed class SmpSmzuDocument(IReadOnlyList<string> lines,
        IReadOnlyList<SmpSmzuRecord> records, string newLine,
        Encoding encoding, char? decimalSeparator)
    {

        /// <summary>
        /// Исходные строки файла без символов перевода строки
        /// </summary>
        public IReadOnlyList<string> Lines { get; } = lines;

        /// <summary>
        /// Разобранные записи файла
        /// </summary>
        public IReadOnlyList<SmpSmzuRecord> Records { get; } = records;

        /// <summary>
        /// Последовательность перевода строки, используемая в файле
        /// </summary>
        public string NewLine { get; } = newLine;

        /// <summary>
        /// Кодировка файла, в которой сохраняется дополненный файл
        /// </summary>
        public Encoding Encoding { get; } = encoding;

        /// <summary>
        /// Десятичный разделитель значений, определенный по содержимому
        /// файла; <c>null</c> , если в файле нет дробных значений
        /// </summary>
        public char? DecimalSeparator { get; } = decimalSeparator;
    }
}
