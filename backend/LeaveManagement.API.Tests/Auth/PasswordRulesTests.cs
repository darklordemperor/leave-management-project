using LeaveManagement.Identity;

namespace LeaveManagement.API.Tests.Auth;

public sealed class PasswordRulesTests
{
    [Theory]
    [InlineData("12345678")]
    [InlineData("87654321")]
    [InlineData("12341234")]
    [InlineData("11111111")]
    [InlineData("aabbaabb")]
    [InlineData("qwertyuiop")]
    [InlineData("1q2w3e4r")]
    [InlineData("abcdefgh1")]
    [InlineData("password")]
    [InlineData("Password@123")]
    [InlineData("P@ssw0rd!")]
    [InlineData("Welcome2027")]
    [InlineData("Summer2027!")]
    [InlineData("Somchai.Suk1")]
    public void Passwords_that_are_tried_first_are_refused(string password)
    {
        Assert.Equal(PasswordRules.TooEasy, PasswordRules.Check(password, "somchai.suk"));
    }

    [Theory]
    [InlineData("blue kettle on the roof")]
    [InlineData("Blue-Kettle-42")]
    [InlineData("xK9vTq2m")]
    [InlineData("ฉันชอบกินข้าวผัด")]
    public void Others_pass_without_special_characters(string password)
    {
        Assert.Null(PasswordRules.Check(password, "somchai.suk"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("xK9vTq2")]
    public void Short_ones_say_so(string? password)
    {
        Assert.Equal(PasswordRules.TooShort, PasswordRules.Check(password));
    }
}
