using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

/// <summary>
/// "Quitar anuncios": pure rules + the real purchase flow through the Editor Fake Store
/// (no account, no charge). Run in PlayMode (batch: -runTests -testPlatform PlayMode).
/// Saves/restores the real flag so running tests never changes the dev's own state.
/// </summary>
public class NoAdsTests
{
    private bool _ownedBefore;

    [SetUp]
    public void SaveFlag()
    {
        AudioListener.volume = 0f; // tests run while people sleep/play
        _ownedBefore = NoAdsEntitlement.IsOwned;
        NoAdsEntitlement.Revoke();
    }

    [TearDown]
    public void RestoreFlag()
    {
        if (_ownedBefore) NoAdsEntitlement.Grant(); else NoAdsEntitlement.Revoke();
    }

    [Test]
    public void ContainsNoAds_MatchesOnlyTheProductId()
    {
        Assert.IsTrue(NoAdsRules.ContainsNoAds(new[] { "x", "remove_ads" }));
        Assert.IsFalse(NoAdsRules.ContainsNoAds(new[] { "remove_ads_2", "REMOVE_ADS" }));
        Assert.IsFalse(NoAdsRules.ContainsNoAds(new string[0]));
        Assert.IsFalse(NoAdsRules.ContainsNoAds(null));
    }

    [Test]
    public void Grant_IsIdempotentAndPersists()
    {
        Assert.IsFalse(NoAdsEntitlement.IsOwned);
        NoAdsEntitlement.Grant();
        NoAdsEntitlement.Grant(); // re-delivered order: still just "owned"
        Assert.IsTrue(NoAdsEntitlement.IsOwned);
    }

    [Test]
    public void RestoreOutcome_ReportsWhatWasFound()
    {
        Assert.AreEqual(PurchaseOutcome.Restored, NoAdsRules.RestoreOutcome(true));
        Assert.AreEqual(PurchaseOutcome.NothingToRestore, NoAdsRules.RestoreOutcome(false));
    }

    [Test]
    public void EveryOutcomeHasASpanishMessage()
    {
        foreach (PurchaseOutcome o in System.Enum.GetValues(typeof(PurchaseOutcome)))
            Assert.IsFalse(string.IsNullOrWhiteSpace(NoAdsRules.Message(o)), o.ToString());
        Assert.AreNotEqual(NoAdsRules.Message(PurchaseOutcome.Bought), NoAdsRules.Message(PurchaseOutcome.Failed));
    }

    [Test]
    public void BuyLabel_ShowsPriceWhenKnown()
    {
        Assert.AreEqual("Comprar", NoAdsRules.BuyLabel(""));
        Assert.AreEqual("Comprar · $1.99", NoAdsRules.BuyLabel("$1.99"));
    }

#if UNITY_ANDROID
    /// <summary>
    /// Fake Store end to end: cancel keeps ads, buying grants, and a "reinstall" (flag wiped,
    /// store still has the order) gets it back through Restore.
    /// </summary>
    [UnityTest]
    public IEnumerator FakeStore_CancelBuyAndRestore()
    {
        PurchaseService service = PurchaseService.Instance;
        if (service == null) service = new GameObject("PurchaseServiceTest").AddComponent<PurchaseService>();
        yield return WaitUntil(() => service.IsReady);
        Assert.IsTrue(service.IsReady, "Fake Store never returned remove_ads");

        PurchaseOutcome? outcome = null;
        void Record(PurchaseOutcome o) => outcome = o;
        service.OnOutcome += Record;
        try
        {
            service.BuyNoAds();
            yield return PressStoreButton("Cancel");
            yield return WaitUntil(() => outcome != null);
            Assert.AreEqual(PurchaseOutcome.Cancelled, outcome);
            Assert.IsFalse(NoAdsEntitlement.IsOwned);

            outcome = null;
            service.BuyNoAds();
            yield return PressStoreButton("Buy");
            yield return WaitUntil(() => outcome != null);
            Assert.AreEqual(PurchaseOutcome.Bought, outcome);
            Assert.IsTrue(NoAdsEntitlement.IsOwned);

            outcome = null;
            NoAdsEntitlement.Revoke();
            service.Restore();
            yield return WaitUntil(() => outcome != null);
            Assert.AreEqual(PurchaseOutcome.Restored, outcome);
            Assert.IsTrue(NoAdsEntitlement.IsOwned);
        }
        finally
        {
            service.OnOutcome -= Record; // the service outlives the test
        }
    }

    private static IEnumerator WaitUntil(System.Func<bool> done)
    {
        float deadline = Time.realtimeSinceStartup + 10f;
        while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
    }

    /// <summary>
    /// IAP's Fake Store asks in a dialog it builds by code; its buttons are named "Button (label)".
    /// </summary>
    private static IEnumerator PressStoreButton(string label)
    {
        string path = $"Button ({label})";
        yield return WaitUntil(() => GameObject.Find(path) != null);
        GameObject button = GameObject.Find(path);
        Assert.IsNotNull(button, $"Fake Store dialog has no '{label}'");
        button.GetComponent<Button>().onClick.Invoke();
        yield return null; // lets the dialog be destroyed before the next purchase
        yield return null;
    }
#endif
}
