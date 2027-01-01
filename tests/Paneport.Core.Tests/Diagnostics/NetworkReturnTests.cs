// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S8.6.6: when the phone's network came back (docs/design/steam-service.md section 4).
public sealed class NetworkReturnTests
{
    private const NetworkPathStatus Up = NetworkPathStatus.Satisfied;
    private const NetworkPathStatus Down = NetworkPathStatus.Unsatisfied;
    private const NetworkPathStatus OnDemand = NetworkPathStatus.Satisfiable;
    private const NetworkPathStatus NotKnown = NetworkPathStatus.Unknown;

    public static TheoryData<string, NetworkPathStatus[], int> Paths => new()
    {
        { "the first path of a run", [Up], 0 },
        { "another network in the place of one that worked", [Up, Up, Up], 0 },
        { "a network that went away", [Up, Down], 0 },
        { "one that came back", [Up, Down, Up], 1 },
        { "one that was away as the app started", [Down, Up], 1 },
        { "two reports of it", [Up, Down, Down, Up, Up], 1 },
        { "one that came back twice", [Up, Down, Up, Down, Up], 2 },
        { "a path that would only come up on demand", [Up, OnDemand, Up], 1 },
        { "one state that nobody knows", [Up, NotKnown, Up], 0 },
        { "one that nobody knows between", [Down, NotKnown, Up], 1 },
    };

    [Theory]
    [MemberData(nameof(Paths))]
    public void OnlyANetworkThatWasAwayComesBack(string what, NetworkPathStatus[] paths, int returns)
    {
        var network = new NetworkReturn();

        Assert.True(returns == paths.Count(network.Note), what);
    }
}
