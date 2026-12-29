using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace Inventory.Desktop.Services;

/// <summary>
/// Lets a paired phone send the Asset ID it just scanned, over Bluetooth LE (no network, no internet). The PC advertises one write-only service; Windows
/// requires an encrypted (paired) link before it accepts a write. Only a short printable Asset ID is accepted; what it opens is decided by the signed-in user.
/// </summary>
public sealed class PhoneScanReceiver
{
    public static readonly Guid ServiceId = new("8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0001");
    public static readonly Guid AssetIdCharacteristicId = new("8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0002");
    public static readonly Guid SessionCharacteristicId = new("8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0003");
    private const int MaxLength = 128;

    private GattServiceProvider? _provider;
    private GattLocalCharacteristic? _sessionOut;

    /// <summary>Called on a background thread with what the phone wrote; true means accepted. A refusal is reported back to the phone.</summary>
    public Func<string, bool>? Handler { get; set; }

    public bool IsRunning => _provider is not null;

    /// <summary>Starts advertising; false when this PC has no usable Bluetooth LE adapter.</summary>
    public async Task<bool> StartAsync()
    {
        if (_provider is not null)
        {
            return true;
        }

        try
        {
            var created = await GattServiceProvider.CreateAsync(ServiceId);
            if (created.Error != BluetoothError.Success)
            {
                return false;
            }

            var characteristic = await created.ServiceProvider.Service.CreateCharacteristicAsync(AssetIdCharacteristicId, new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Write,
                WriteProtectionLevel = GattProtectionLevel.EncryptionRequired,
                UserDescription = "Asset ID",
            });
            if (characteristic.Error != BluetoothError.Success)
            {
                return false;
            }

            // PC -> phone: tells the connected scanner page that a scan session has started, so its camera opens by itself.
            var notify = await created.ServiceProvider.Service.CreateCharacteristicAsync(SessionCharacteristicId, new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Notify,
                ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
                UserDescription = "Scan session",
            });
            if (notify.Error != BluetoothError.Success)
            {
                return false;
            }

            _sessionOut = notify.Characteristic;
            characteristic.Characteristic.WriteRequested += OnWriteRequested;
            created.ServiceProvider.StartAdvertising(new GattServiceProviderAdvertisingParameters { IsConnectable = true, IsDiscoverable = true });
            _provider = created.ServiceProvider;
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Stop()
    {
        _provider?.StopAdvertising();
        _provider = null;
        _sessionOut = null;
    }

    /// <summary>Sends text to every phone subscribed over the encrypted link. Returns how many phones were notified (0 when none is connected).</summary>
    public async Task<int> PushAsync(string text)
    {
        if (_sessionOut is not { } characteristic || characteristic.SubscribedClients.Count == 0)
        {
            return 0;
        }

        var writer = new DataWriter();
        writer.WriteString(text);
        try
        {
            var results = await characteristic.NotifyValueAsync(writer.DetachBuffer());
            return results.Count(r => r.Status == GattCommunicationStatus.Success);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return 0;
        }
    }

    private async void OnWriteRequested(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            var request = await args.GetRequestAsync();
            var payload = Parse(request.Value);
            var accepted = payload is not null && Handler?.Invoke(payload) == true;
            if (request.Option == GattWriteOption.WriteWithResponse)
            {
                if (accepted)
                {
                    request.Respond();
                }
                else
                {
                    request.RespondWithProtocolError(GattProtocolError.WriteNotPermitted);
                }
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    internal static string? Parse(IBuffer buffer)
    {
        if (buffer.Length is 0 or > MaxLength * 4)
        {
            return null;
        }

        var text = DataReader.FromBuffer(buffer).ReadString(buffer.Length).Trim();
        return text.Length is > 0 and <= MaxLength && !text.Any(char.IsControl) ? text : null;
    }
}
