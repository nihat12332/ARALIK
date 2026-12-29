using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace Aralik
{
    /// <summary>Unity Authentication and Unity Relay. Both sides connect outwards, so no router or firewall has to be opened.</summary>
    public static class Online
    {
        /// <summary>The id of the Unity Cloud project is baked into the player when it is built.</summary>
        public static bool Linked => !string.IsNullOrEmpty(Application.cloudProjectId);

        static Task signingIn;

        static async Task SignIn()
        {
            if (!Linked)
            {
                throw new NetFault("net.relay.unlinked", true);
            }
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                NetLog.Write("relay", "Unity hizmetleri başlatılıyor");
                var options = new InitializationOptions();
                if (Launch.Testing && Launch.Has("name"))
                {
                    // several copies on one machine need an account each
                    string profile = Regex.Replace(Launch.Text("name", "test"), "[^A-Za-z0-9_-]", "");
                    if (profile.Length > 0) options.SetProfile(profile.Substring(0, Mathf.Min(30, profile.Length)));
                }
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                NetLog.Write("relay", "adsız oturum açılıyor");
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
                NetLog.Write("relay", "oturum açıldı");
            }
        }

        static async Task Ready()
        {
            if (signingIn == null || signingIn.IsFaulted || signingIn.IsCanceled || (signingIn.IsCompleted && !AuthenticationService.Instance.IsSignedIn))
            {
                signingIn = SignIn();
            }
            await signingIn;
        }

        /// <summary>Runs a request, tries short outages again and turns every failure into a reason for the player.</summary>
        static async Task<T> Ask<T>(string what, Func<Task<T>> request, bool joining = false)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await Ready();
                    return await request();
                }
                catch (NetFault)
                {
                    throw;
                }
                catch (Exception e)
                {
                    NetFault fault = Explain(e, joining);
                    NetLog.Write("relay", $"{what} başarısız ({attempt}): {fault.Reason} <- {e.GetType().Name} {(e is RequestFailedException r ? r.ErrorCode.ToString() : "")} ");
                    if (fault.Final || attempt >= 3)
                    {
                        throw fault;
                    }
                    await Task.Delay(700 * attempt);
                }
            }
        }

        static NetFault Explain(Exception e, bool joining)
        {
            if (e is RelayServiceException relay)
            {
                switch (relay.Reason)
                {
                    case RelayExceptionReason.JoinCodeNotFound:
                    case RelayExceptionReason.AllocationNotFound:
                    case RelayExceptionReason.EntityNotFound:
                    case RelayExceptionReason.InvalidRequest when joining:
                    case RelayExceptionReason.InvalidArgument when joining:
                        return new NetFault("net.relay.code", true, e.Message);
                    case RelayExceptionReason.Unauthorized:
                    case RelayExceptionReason.Forbidden:
                    case RelayExceptionReason.InactiveProject:
                        return new NetFault("net.relay.disabled", true, e.Message);
                    case RelayExceptionReason.RateLimited:
                        return new NetFault("net.relay.rate", true, e.Message);
                    case RelayExceptionReason.NetworkError:
                        return new NetFault("net.offline", false, e.Message);
                    default:
                        return new NetFault("net.relay.service|" + (int)relay.Reason, false, e.Message);
                }
            }
            if (e is RequestFailedException failed)
            {
                if (failed.ErrorCode == CommonErrorCodes.TransportError || failed.ErrorCode == CommonErrorCodes.Timeout)
                {
                    return new NetFault("net.offline", false, e.Message);
                }
                if (failed.ErrorCode == CommonErrorCodes.TooManyRequests)
                {
                    return new NetFault("net.relay.rate", true, e.Message);
                }
                return new NetFault("net.relay.auth|" + failed.ErrorCode, failed.ErrorCode == CommonErrorCodes.Forbidden, e.Message);
            }
            return new NetFault("net.relay.service|" + e.GetType().Name, false, e.Message);
        }

        public static async Task<(UtpLink link, string code)> Host(int guests, bool web)
        {
            Allocation allocation = await Ask("yer ayırma", () => RelayService.Instance.CreateAllocationAsync(guests));
            string code = await Ask("davet kodu alma", () => RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId));
            RelayServerData data = allocation.ToRelayServerData(web ? RelayProtocol.WSS : RelayProtocol.DTLS);
            NetLog.Write("relay", $"yer ayrıldı: bölge {allocation.Region}, {(web ? "WSS" : "DTLS")}, en çok {guests} misafir");
            UtpLink link = UtpLink.HostRelay(data, web);
            if (link == null)
            {
                throw new NetFault("net.relay.service|bind", false);
            }
            return (link, code);
        }

        public static async Task<ILink> Join(string code, bool web)
        {
            JoinAllocation allocation = await Ask("koda katılma", () => RelayService.Instance.JoinAllocationAsync(code), true);
            NetLog.Write("relay", $"kod bulundu: bölge {allocation.Region}, {(web ? "WSS" : "DTLS")} ile bağlanılıyor");
            return UtpLink.JoinRelay(allocation.ToRelayServerData(web ? RelayProtocol.WSS : RelayProtocol.DTLS), web);
        }
    }
}
