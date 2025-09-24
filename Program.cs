using System;
using System.Runtime.InteropServices.Marshalling;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using SkiaSharp;

namespace Telegram_Meme_Bot
{
    internal class Program
    {

        public class UserState
        {
            public byte[] ImageBytes { get; set; }
            public string TopText { get; set; }
            public string BottomText { get; set; }
            public int Step { get; set; }
        }

        private static Dictionary<long, UserState> userStates = new Dictionary<long, UserState>();
        static async Task Main(string[] args)
        {
            using var cts = new CancellationTokenSource();
            var bot = new TelegramBotClient("7100024307:AAF6NV3ftmEnrKlEskMfxbHQwCvt7LcwQl0", cancellationToken: cts.Token);
            var me = await bot.GetMe(cancellationToken: cts.Token);
            bot.OnMessage += OnMessage;
            bot.OnError += OnError;

            Console.WriteLine($"@{me.Username} is running... Press Enter to terminate");
            Console.ReadLine();
            cts.Cancel(); // stop the bot

            async Task OnError(Exception exception, HandleErrorSource source)
            {
                Console.WriteLine(exception);
                //throw new NotImplementedException();
            }

            async Task OnMessage(Message msg, UpdateType type)
            {
                var text = msg.Text;
                var image = msg.Photo;

                if(userStates.TryGetValue(msg.Chat.Id, out var state))
                {
                    await HandleInput(state, msg, bot, cts.Token);
                    return;
                }

                if (text == "/start")
                {
                    await bot.SendMessage(msg.Chat, "Привет! Я способен добавлять текст к фото! Отправь и увидишь!");
                }
                else if(image != null && image.Length > 0)
                {
                    var photo = image[^1];

                    var fileInfo = await bot.GetFile(photo.FileId);
                    using var stream = new MemoryStream();
                    await bot.DownloadFile(fileInfo.FilePath, stream, cts.Token);

                    var imageBytes = stream.ToArray();

                    Console.WriteLine($"Байты на обработку: {imageBytes.Length}");

                    userStates[msg.Chat.Id] = new UserState
                    {
                        ImageBytes = imageBytes,
                        Step = 1
                    };

                    await bot.SendMessage(msg.Chat.Id, "Отлично! Теперь введите текст для верха изображения!");
                }
                else if(text != null && text != "/start")
                {
                    await bot.SendMessage(msg.Chat.Id, "Пожалуйста, отправьте изображение!");
                }
            }
        }

        private static async Task HandleInput(UserState state, Message msg, TelegramBotClient bot, CancellationToken cancellationToken)
        {
            var chatId = msg.Chat.Id;
            var text = msg.Text;

            if (state.Step == 1)
            {
                state.TopText = text;
                state.Step = 2;
                await bot.SendMessage(chatId, "Хорошо! Теперь введите текст для низа изображения!");
            }
            else if (state.Step == 2)
            {
                state.BottomText = text;

                await HandleImage(state, chatId, bot, cancellationToken);

                userStates.Remove(chatId);
            }

        }
        private static byte[] AddTextToImage(byte[] imageBytes, string TopText, string BottomText)
        {
            using var ogStream = new MemoryStream(imageBytes);
            using var bitmap = SKBitmap.Decode(ogStream);

            using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height));
            var canvas = surface.Canvas;

            canvas.DrawBitmap(bitmap, 0, 0);

            var textColor = SKColors.White;
            var strokeColor = SKColors.Black;

            const float strokeWidth = 3f;

            float baseFontSize = bitmap.Width / 15f;
            baseFontSize = Math.Max(20, Math.Min(baseFontSize, 60));

            using var textPaint = new SKPaint
            {
                Color = textColor,
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                TextAlign = SKTextAlign.Center,
                Typeface = SKTypeface.FromFamilyName("Impact")
            };

            using var strokePaint = new SKPaint
            {
                Color = strokeColor,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = strokeWidth,
                TextAlign = SKTextAlign.Center,
                Typeface = SKTypeface.FromFamilyName("Impact")
            };

            float GetFontSize(string text, float maxWidth, float initialSize)
            {
                float fontSize = initialSize;
                textPaint.TextSize = fontSize;
                strokePaint.TextSize = fontSize;

                while(textPaint.MeasureText(text) > maxWidth && fontSize > 10)
                {
                    fontSize -= 2f;
                    textPaint.TextSize = fontSize;
                    strokePaint.TextSize = fontSize;
                }
                return fontSize;
            }

            float TopSize = GetFontSize(TopText, bitmap.Width * 0.9f, baseFontSize);
            float BottomSize = GetFontSize(BottomText, bitmap.Height * 0.9f, baseFontSize);

            float finalFontSize = Math.Min(TopSize, BottomSize);
            textPaint.TextSize = finalFontSize;
            strokePaint.TextSize = finalFontSize;

            float yPadding = bitmap.Height * 0.05f;
            float xCenter = bitmap.Width / 2f;

            if (!string.IsNullOrEmpty(TopText))
            {
                float topY = yPadding + finalFontSize;
                canvas.DrawText(TopText, xCenter, topY, strokePaint);
                canvas.DrawText(TopText, xCenter, topY, textPaint);
            }

            if (!string.IsNullOrEmpty(BottomText))
            {
                float bottomY = bitmap.Height - yPadding;
                canvas.DrawText(BottomText, xCenter, bottomY, strokePaint);
                canvas.DrawText(BottomText, xCenter, bottomY, textPaint);
            }

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var resultStream = new MemoryStream();
            data.SaveTo(resultStream);

            return resultStream.ToArray();
        }


        private static async Task HandleImage(UserState state, long chatId, TelegramBotClient bot, CancellationToken token)
        {
            try
            {
                Console.WriteLine($"Обработка... верхний текст: {state.TopText}, нижний текст: {state.BottomText}");

                var processedImage = AddTextToImage(state.ImageBytes, state.TopText, state.BottomText);

                using var stream = new MemoryStream(processedImage);
                await bot.SendPhoto(chatId, new InputFileStream(stream, "meme.jpg"),
                    caption: $"Мем готов!",
                    cancellationToken: token);
            }
            catch (Exception e)
            {
                Console.WriteLine($"Ошибка при обработке: {e}");
                await bot.SendMessage(chatId, "Произошла ошибка. Попробуйте ещё раз!");
                userStates.Remove(chatId);
            }
        }
    }
}