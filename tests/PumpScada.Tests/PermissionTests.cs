using PumpScada.Core.Models;
using PumpScada.Core.Services;
using Xunit;

namespace PumpScada.Tests;

public class PasswordHashTests
{
    [Fact]
    public void Hash_Verifies_With_Correct_Password()
    {
        var (hash, salt) = UserService.CreateHash("123456");

        Assert.True(UserService.Verify("123456", hash, salt));
        Assert.False(UserService.Verify("654321", hash, salt));
    }

    [Fact]
    public void Same_Password_Produces_Different_Hashes()
    {
        var first = UserService.CreateHash("123456");
        var second = UserService.CreateHash("123456");

        Assert.NotEqual(first.Hash, second.Hash); // 盐值不同
        Assert.NotEqual(first.Salt, second.Salt);
        Assert.True(UserService.Verify("123456", first.Hash, first.Salt));
        Assert.True(UserService.Verify("123456", second.Hash, second.Salt));
    }

    [Fact]
    public void Empty_Hash_Never_Verifies()
    {
        Assert.False(UserService.Verify("123456", string.Empty, string.Empty));
    }
}

public class RolePermissionTests
{
    [Theory]
    [InlineData(UserRole.Viewer, false, false)]
    [InlineData(UserRole.Operator, true, false)]
    [InlineData(UserRole.Engineer, true, true)]
    [InlineData(UserRole.Admin, true, true)]
    public void Role_Maps_To_Permissions(UserRole role, bool canOperate, bool canEditConfig)
    {
        var user = new UserAccount { Role = role };

        Assert.True(user.Can(Permission.ViewData));
        Assert.Equal(canOperate, user.Can(Permission.OperateDevice));
        Assert.Equal(canEditConfig, user.Can(Permission.EditTagConfig));
        Assert.Equal(role >= UserRole.Admin, user.Can(Permission.ManageUser));
    }
}
