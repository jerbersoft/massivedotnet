using MassiveDotNet.FixtureCapture;

using CancellationTokenSource cancellation = new();
Console.CancelKeyPress += Cancel;
try
{
    return await CaptureApplication.RunAsync(args, null, Console.Out, Console.Error, Environment.GetEnvironmentVariable,
        null, CaptureClient.CreateProductionHandler, cancellation.Token);
}
finally
{
    Console.CancelKeyPress -= Cancel;
}

void Cancel(object? sender, ConsoleCancelEventArgs eventArgs)
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
}
