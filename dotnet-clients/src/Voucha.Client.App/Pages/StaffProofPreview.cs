#if MACCATALYST
using CoreGraphics;
using nfloat = System.Runtime.InteropServices.NFloat;
using Foundation;
using ImageIO;
using UIKit;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

/// <summary>Only inert pixels reach the page. Never hand private evidence to a file or link handler.</summary>
internal static class StaffProofPreview
{
  private const int Side = 1600;

  internal static View Create(byte[] bytes, Action failed)
  {
    var image = new Image { HeightRequest = 560, Aspect = Aspect.AspectFit };
    SemanticProperties.SetDescription(image, UiCopy.Localize(UiMessageKey.SharedProofHeading));
    if (!bytes.AsSpan().StartsWith("%PDF-"u8))
    {
      using var data = NSData.FromArray(bytes);
      using var source = CGImageSource.FromData(data, new CGImageOptions { ShouldCache = false });
      if (source?.TypeIdentifier is not ("public.jpeg" or "public.png")) throw new InvalidDataException();
      using var thumbnail = source.CreateThumbnail(0, new CGImageThumbnailOptions
      {
        CreateThumbnailFromImageAlways = true,
        CreateThumbnailWithTransform = true,
        MaxPixelSize = Side,
        ShouldCache = false,
      }) ?? throw new InvalidDataException();
      using var photo = UIImage.FromImage(thumbnail);
      image.Source = Pixels(photo);
      return image;
    }

    var count = RenderPage(bytes, 1, image);
    if (count == 1) return image;
    var step = new Stepper { Maximum = count, Minimum = 1, Value = 1 };
    var page = new Label { Text = UiCopy.FormatNumber(1) };
    step.ValueChanged += (_, args) =>
    {
      try
      {
        var number = (int)args.NewValue;
        RenderPage(bytes, number, image);
        page.Text = UiCopy.FormatNumber(number);
      }
      catch (Exception)
      {
        image.Source = null;
        failed();
      }
    };
    return new VerticalStackLayout { Children = { image, page, step } };
  }

  private static int RenderPage(byte[] bytes, int number, Image image)
  {
    using var provider = new CGDataProvider(bytes);
    using var pdf = new CGPDFDocument(provider);
    if (!pdf.IsUnlocked || number < 1 || number > pdf.Pages) throw new InvalidDataException();
    using var page = pdf.GetPage(number) ?? throw new InvalidDataException();
    var crop = page.GetBoxRect(CGPDFBox.Crop);
    var sideways = page.RotationAngle % 180 != 0;
    var width = sideways ? crop.Height : crop.Width;
    var height = sideways ? crop.Width : crop.Height;
    var scale = (nfloat)(Side / Math.Max((double)width, (double)height));
    var pixelWidth = Math.Round((double)(width * scale));
    var pixelHeight = Math.Round((double)(height * scale));
    if (!(pixelWidth >= 1 && pixelWidth <= Side && pixelHeight >= 1 && pixelHeight <= Side))
      throw new InvalidDataException();
    var bounds = new CGRect(0, 0, pixelWidth, pixelHeight);
    var pageBounds = new CGRect(0, 0, width, height);
    using var format = new UIGraphicsImageRendererFormat { Scale = 1, Opaque = true };
    using var renderer = new UIGraphicsImageRenderer(bounds, format);
    using var result = renderer.CreateImage(canvas =>
    {
      var context = canvas.CGContext;
      context.SetFillColor(UIColor.White.CGColor);
      context.FillRect(bounds);
      context.TranslateCTM(0, bounds.Height);
      context.ScaleCTM(scale, -scale);
      context.ConcatCTM(page.GetDrawingTransform(CGPDFBox.Crop, pageBounds, 0, true));
      context.DrawPDFPage(page);
    });
    image.Source = Pixels(result);
    return checked((int)pdf.Pages);
  }

  private static ImageSource Pixels(UIImage image)
  {
    using var data = image.AsPNG() ?? throw new InvalidDataException();
    var png = data.ToArray();
    return ImageSource.FromStream(() => new MemoryStream(png, writable: false));
  }
}
#endif
