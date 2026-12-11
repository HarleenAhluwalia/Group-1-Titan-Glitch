
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class ChairAnomalyDetectionTests
{
    private GameObject player;
    private GameObject chair;
    private Component anomaly;
    private Type anomalyType;

    [SetUp]
    public void SetUp()
    {
        anomalyType = AppDomain.CurrentDomain
            .GetAssemblies()
            .Select(a => a.GetType("ChairAnomaly"))
            .FirstOrDefault(t => t != null);

        Assert.IsNotNull(anomalyType);

        player = new GameObject("TestPlayer");
        player.transform.position =
            new Vector3(0, 1000, 0);

        chair = GameObject.CreatePrimitive(
            PrimitiveType.Cube
        );

        chair.name = "TestChair";
        chair.transform.position =
            new Vector3(0, 1000, 5);

        anomaly = chair.AddComponent(anomalyType);

        SetField("player", player.transform);
        SetField("detectionRange", 10f);
        SetField("lookThreshold", 0.8f);

        Physics.SyncTransforms();
    }

    private void SetField(string name, object value)
    {
        var field = anomalyType.GetField(name);

        Assert.IsNotNull(field, name);
        field.SetValue(anomaly, value);
    }

    private bool IsPlayerLooking()
    {
        var method = anomalyType.GetMethod(
            "IsPlayerLookingAtMe",
            BindingFlags.Instance |
            BindingFlags.NonPublic
        );

        Assert.IsNotNull(method);

        Physics.SyncTransforms();

        return (bool)method.Invoke(anomaly, null);
    }

    [Test]
    public void LookingDirectlyAtChair_IsDetected()
    {
        player.transform.forward = Vector3.forward;

        Assert.IsTrue(IsPlayerLooking());
    }

    [Test]
    public void LookingAway_IsNotDetected()
    {
        player.transform.forward = Vector3.back;

        Assert.IsFalse(IsPlayerLooking());
    }

    [Test]
    public void LookingSideways_IsNotDetected()
    {
        player.transform.forward = Vector3.right;

        Assert.IsFalse(IsPlayerLooking());
    }

    [Test]
    public void LookingBack_IsDetectedAgain()
    {
        player.transform.forward = Vector3.back;
        Assert.IsFalse(IsPlayerLooking());

        player.transform.forward = Vector3.forward;
        Assert.IsTrue(IsPlayerLooking());
    }

    [Test]
    public void OutsideDetectionRange_IsNotDetected()
    {
        chair.transform.position =
            new Vector3(0, 1000, 15);

        player.transform.forward = Vector3.forward;

        Assert.IsFalse(IsPlayerLooking());
    }

    [Test]
    public void MissingPlayerReference_DoesNotThrow()
    {
        SetField("player", null);

        var method = anomalyType.GetMethod(
            "Update",
            BindingFlags.Instance |
            BindingFlags.NonPublic
        );

        Assert.IsNotNull(method);

        Assert.DoesNotThrow(
            () => method.Invoke(anomaly, null)
        );
    }

    // SCRUM-86: Viewing-angle boundary regression tests
    [TestCase(35f, true)]
    [TestCase(-35f, true)]
    [TestCase(40f, false)]
    [TestCase(-40f, false)]
    public void ViewingAngleBoundary_ReturnsExpectedDetection(
        float angle, bool expected)
    {
        player.transform.forward =
            Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

        Assert.AreEqual(expected, IsPlayerLooking());
    }

    // SCRUM-86: Obstructed line-of-sight regression test
    [Test]
    public void ObstructedLineOfSight_DetectionRestoredWhenCleared()
    {
        player.transform.forward = Vector3.forward;

        Assert.IsTrue(IsPlayerLooking());

        GameObject obstacle =
            GameObject.CreatePrimitive(PrimitiveType.Cube);

        try
        {
            obstacle.name = "TestObstacle";
            obstacle.transform.position =
                new Vector3(0, 1000, 2.5f);

            Assert.IsFalse(
                IsPlayerLooking(),
                "The obstacle should block detection of the chair."
            );

            obstacle.transform.position =
                new Vector3(3, 1000, 2.5f);

            Assert.IsTrue(
                IsPlayerLooking(),
                "Detection should resume when the obstacle is removed."
            );
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(obstacle);
        }
    }

    // SCRUM-86: Missing raycast target regression test
    [Test]
    public void DisabledChairCollider_IsNotDetected()
    {
        player.transform.forward = Vector3.forward;

        Assert.IsTrue(IsPlayerLooking());

        Collider chairCollider = chair.GetComponent<Collider>();

        Assert.IsNotNull(chairCollider);

        chairCollider.enabled = false;

        Assert.IsFalse(
            IsPlayerLooking(),
            "The chair should not be detected without an enabled collider."
        );
    }


    [TearDown]
    public void TearDown()
    {
        if (chair != null)
            UnityEngine.Object.DestroyImmediate(chair);

        if (player != null)
            UnityEngine.Object.DestroyImmediate(player);
    }
}
