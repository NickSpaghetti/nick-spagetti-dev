using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class AllocationGateTests
{
    [Fact]
    public void NanoId_IsValid_AllocatesZeroBytes()
    {
        const string validId = "a1b2c3d4e5f6";
        const string invalidId = "INVALID_ID!!";

        // Warm up JIT / static state before measuring.
        _ = NanoId.IsValid(validId);
        _ = NanoId.IsValid(invalidId);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            _ = NanoId.IsValid(validId);
            _ = NanoId.IsValid(invalidId);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
