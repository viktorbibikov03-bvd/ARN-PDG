namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Обязательное состояние СКРМ в кодировке position_dev
    /// </summary>
    public enum MandatoryPosition
    {
        /// <summary>
        /// Обязательно включено
        /// </summary>
        On = 0,

        /// <summary>
        /// Обязательно отключено
        /// </summary>
        Off = 1,

        /// <summary>
        /// Обязательное состояние не задано
        /// </summary>
        Unspecified = 2
    }
}
