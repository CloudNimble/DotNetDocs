using System;
using CloudNimble.DotNetDocs.Tests.Shared;
using FluentAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CloudNimble.DotNetDocs.Tests.Core.Helpers
{

    /// <summary>
    /// Tests for <see cref="BaselineAssert"/> JSON comparison.
    /// </summary>
    [TestClass]
    public class BaselineAssertTests : DotNetDocsTestBase
    {

        #region Tests

        [TestMethod]
        public void JsonMatches_AcceptsFileCrLfAgainstLf()
        {
            BaselineAssert.JsonMatches("{\r\n  \"a\": 1\r\n}", "{\n  \"a\": 1\n}");
        }

        [TestMethod]
        public void JsonMatches_TreatsEscapedCrLfInStringsAsLf()
        {
            var windows = """{ "examples": "<code>\r\nvar x = 1;\r\n</code>" }""";
            var unix = """{ "examples": "<code>\nvar x = 1;\n</code>" }""";

            BaselineAssert.JsonMatches(unix, windows);
        }

        [TestMethod]
        public void JsonMatches_FailsWhenContentDiffers()
        {
            var act = () => BaselineAssert.JsonMatches("""{ "a": 1 }""", """{ "a": 2 }""");

            act.Should().Throw<AssertFailedException>()
                .WithMessage("*JSON output has changed*");
        }

        #endregion

    }

}
