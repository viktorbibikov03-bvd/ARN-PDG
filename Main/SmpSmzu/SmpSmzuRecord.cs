namespace VrdoPdg.Model.SmpSmzu
{
    /// <summary>
    /// Запись файла smp_smzu.csv: изменение параметра элемента сети в
    /// диапазоне часов. Формат строки: «тип;час начала;час конца;адрес
    /// 1;адрес 2;адрес 3;значение 1;значение 2;значение 3»
    /// </summary>
    /// <remarks>
    /// Создает запись файла smp_smzu.csv
    /// </remarks>
    /// <param name="typeCode">Код типа записи</param>
    /// <param name="startHour">Номер часа начала действия
    /// смены параметра</param>
    /// <param name="endHour">Номер часа конца действия
    /// смены параметра</param>
    /// <param name="address1">Адрес 1: номер узла, реактора
    /// или узла начала ветви</param>
    /// <param name="address2">Адрес 2: номер узла конца ветви</param>
    /// <param name="address3">Адрес 3: номер параллельности ветви</param>
    /// <param name="value1">Значение 1</param>
    /// <param name="value2">Значение 2</param>
    /// <param name="value3">Значение 3</param>
    /// <param name="lineNumber">Номер строки в файле</param>
    public sealed class SmpSmzuRecord(int typeCode, int startHour, int endHour,
        int address1, int address2, int address3, double? value1,
        double? value2, double? value3, int lineNumber)
    {

        /// <summary>
        /// Код типа записи
        /// </summary>
        public int TypeCode { get; } = typeCode;

        /// <summary>
        /// Тип записи
        /// </summary>
        public SmpSmzuRecordType Type => (SmpSmzuRecordType)TypeCode;

        /// <summary>
        /// Номер часа начала действия смены параметра
        /// </summary>
        public int StartHour { get; } = startHour;

        /// <summary>
        /// Номер часа конца действия смены параметра
        /// </summary>
        public int EndHour { get; } = endHour;

        /// <summary>
        /// Адрес 1: номер узла, номер СКРМ в таблице «Реакторы» или номер
        /// узла начала ветви
        /// </summary>
        public int Address1 { get; } = address1;

        /// <summary>
        /// Адрес 2: номер узла окончания ветви
        /// </summary>
        public int Address2 { get; } = address2;

        /// <summary>
        /// Адрес 3: номер параллельности ветви
        /// </summary>
        public int Address3 { get; } = address3;

        /// <summary>
        /// Значение 1; <c>null</c> , если поле не заполнено
        /// </summary>
        public double? Value1 { get; } = value1;

        /// <summary>
        /// Значение 2; <c>null</c> , если поле не заполнено
        /// </summary>
        public double? Value2 { get; } = value2;

        /// <summary>
        /// Значение 3; <c>null</c> , если поле не заполнено
        /// </summary>
        public double? Value3 { get; } = value3;

        /// <summary>
        /// Номер строки в файле; 0 — запись сформирована системой
        /// </summary>
        public int LineNumber { get; } = lineNumber;
    }
}
