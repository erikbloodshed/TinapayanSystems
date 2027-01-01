using System.Net;
using System.Text;
using AwesomeAssertions;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup.Tests.Rules;

/// <summary>DiscoveryMessage: the question setup broadcasts and the answer it takes (docs/adr/0030).</summary>
public class DiscoveryMessageTests
{
    [Test]
    public void The_question_is_256_bytes_starting_with_its_words()
    {
        var request = DiscoveryMessage.Request();

        request.Should().HaveCount(256);
        Encoding.ASCII.GetString(request, 0, 15).Should().Be("TinapayanMMS?1\n");
        request.Skip(15).Should().OnlyContain(b => b == 0);
    }

    [Test]
    public void An_answer_names_the_pc_and_its_https_port()
    {
        var answer = Encoding.ASCII.GetBytes("TinapayanMMS!1\npc=OFFICE-PC\nport=5292\n");

        DiscoveryMessage.ParseAnswer(answer, answer.Length).Should().Be(("OFFICE-PC", 5292));
    }

    [Test]
    [Arguments("TinapayanMMS?1\npc=OFFICE-PC\nport=5292\n")]
    [Arguments("TinapayanMMS!2\npc=OFFICE-PC\nport=5292\n")]
    [Arguments("TinapayanMMS!1\npc=OFFICE computer\nport=5292\n")]
    [Arguments("TinapayanMMS!1\npc=OFFICE-PC\nport=99999\n")]
    [Arguments("TinapayanMMS!1\nport=5292\n")]
    [Arguments("HTTP/1.1 200 OK\n")]
    public void Anything_else_is_no_answer(string text)
    {
        var answer = Encoding.ASCII.GetBytes(text);

        DiscoveryMessage.ParseAnswer(answer, answer.Length).Should().BeNull();
    }

    [Test]
    public void An_answer_longer_than_the_question_is_no_answer()
    {
        var answer = Encoding.ASCII.GetBytes("TinapayanMMS!1\npc=OFFICE-PC\nport=5292\n" + new string('x', 300));

        DiscoveryMessage.ParseAnswer(answer, answer.Length).Should().BeNull();
    }

    [Test]
    public void A_subnets_broadcast_address_is_its_host_bits_set()
    {
        ServerFinder.SubnetBroadcast(IPAddress.Parse("192.168.1.20"), IPAddress.Parse("255.255.255.0"))
            .Should().Be(IPAddress.Parse("192.168.1.255"));
        ServerFinder.SubnetBroadcast(IPAddress.Parse("10.4.7.9"), IPAddress.Parse("255.255.252.0"))
            .Should().Be(IPAddress.Parse("10.4.7.255"));
    }
}
