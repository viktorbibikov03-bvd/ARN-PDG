namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Обязательное положение СКРМ в кодировке position_dev.
    /// </summary>
    public enum MandatoryPosition
    {
        /// <summary>
        /// Обязательно включено.
        /// </summary>
        On = 0,

        /// <summary>
        /// Обязательно отключено.
        /// </summary>
        Off = 1,

        /// <summary>
        /// Обязательное положение не задано.
        /// </summary>
        Unspecified = 2
    }
}
