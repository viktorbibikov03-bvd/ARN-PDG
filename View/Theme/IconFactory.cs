using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace VrdoPdg.View.Theme
{
    /// <summary>
    /// Коды значков Segoe MDL2 Assets и создание их изображений.
    /// Если шрифт не установлен, изображения значков не создаются.
    /// </summary>
    internal static class IconFactory
    {
        /// <summary>
        /// Загрузить.
        /// </summary>
        public const char Upload = '\uE898';

        /// <summary>
        /// Сохранить.
        /// </summary>
        public const char Save = '\uE74E';

        /// <summary>
        /// Справка.
        /// </summary>
        public const char Help = '\uE897';

        /// <summary>
        /// Запустить.
        /// </summary>
        public const char Play = '\uE768';

        /// <summary>
        /// Остановить.
        /// </summary>
        public const char Stop = '\uE71A';

        /// <summary>
        /// Предпросмотр.
        /// </summary>
        public const char View = '\uE890';

        /// <summary>
        /// Архив.
        /// </summary>
        public const char Archive = '\uE7B8';

        /// <summary>
        /// Настройка; базовый значок доступен и в Windows Server 2016.
        /// </summary>
        public const char Settings = '\uE713';

        /// <summary>
        /// Флажок.
        /// </summary>
        public const char CheckMark = '\uE73E';

        /// <summary>
        /// Закрыть.
        /// </summary>
        public const char Close = '\uE8BB';

        /// <summary>
        /// Назад.
        /// </summary>
        public const char Back = '\uE72B';

        /// <summary>
        /// Документ.
        /// </summary>
        public const char Document = '\uE8A5';

        /// <summary>
        /// Информация.
        /// </summary>
        public const char Info = '\uE946';

        /// <summary>
        /// Предупреждение.
        /// </summary>
        public const char Warning = '\uE7BA';

        /// <summary>
        /// Изменить.
        /// </summary>
        public const char Edit = '\uE70F';

        /// <summary>
        /// Добавить.
        /// </summary>
        public const char Add = '\uE710';

        /// <summary>
        /// Удалить.
        /// </summary>
        public const char Delete = '\uE74D';

        /// <summary>
        /// Вверх.
        /// </summary>
        public const char Up = '\uE74A';

        /// <summary>
        /// Вниз.
        /// </summary>
        public const char Down = '\uE74B';

        /// <summary>
        /// Поиск.
        /// </summary>
        public const char Search = '\uE721';

        /// <summary>
        /// Список.
        /// </summary>
        public const char List = '\uE8FD';

        /// <summary>
        /// Обновление (строка хода расчета).
        /// </summary>
        public const char Refresh = '\uE72C';

        /// <summary>
        /// Сравнить.
        /// </summary>
        public const char Compare = '\uE89A';

        /// <summary>
        /// Шрифт значков Windows 10 и 11.
        /// </summary>
        private const string IconFamily = "Segoe MDL2 Assets";

        /// <summary>
        /// Созданные изображения по значку, цвету и размеру.
        /// </summary>
        private static readonly
            Dictionary<(char Glyph, int Color, int Size), Image> _images =
            new Dictionary<(char Glyph, int Color, int Size), Image>();

        /// <summary>
        /// Признак наличия шрифта значков.
        /// </summary>
        private static readonly bool _isFontAvailable = IsFontInstalled();

        /// <summary>
        /// Возвращает изображение значка.
        /// </summary>
        /// <param name="glyph">
        /// Код значка.
        /// </param>
        /// <param name="color">
        /// Цвет значка.
        /// </param>
        /// <param name="size">
        /// Размер изображения, пикселей.
        /// </param>
        /// <returns>
        /// Изображение или <c>null</c> , если шрифт значков не установлен.
        /// </returns>
        public static Image? Create(char glyph, Color color, int size)
        {
            if (!_isFontAvailable)
            {
                return null;
            }

            Image? image;
            if (_images.TryGetValue((glyph, color.ToArgb(), size), out image))
            {
                return image;
            }

            Bitmap bitmap = new Bitmap(size, size);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                using (Font font = new Font(IconFamily, size * 0.62f,
                    FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    using (SolidBrush brush = new SolidBrush(color))
                    {
                        using (StringFormat format = new StringFormat())
                        {
                            graphics.TextRenderingHint =
                                TextRenderingHint.AntiAliasGridFit;
                            format.Alignment = StringAlignment.Center;
                            format.LineAlignment = StringAlignment.Center;
                            graphics.DrawString(glyph.ToString(), font, brush,
                                new RectangleF(0, 0, size, size), format);
                        }
                    }
                }
            }

            _images[(glyph, color.ToArgb(), size)] = bitmap;
            return bitmap;
        }

        /// <summary>
        /// Проверяет, установлен ли шрифт значков
        /// </summary>
        /// <returns>
        /// <c>true</c> , если шрифт установлен.
        /// </returns>
        private static bool IsFontInstalled()
        {
            using (InstalledFontCollection fonts =
                new InstalledFontCollection())
            {
                foreach (FontFamily family in fonts.Families)
                {
                    if (family.Name == IconFamily)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
