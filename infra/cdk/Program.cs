using Amazon.CDK;
using DeliveryTracker.Infra;

var app = new App();

// One environment for now: "dev" in Frankfurt. Production gets its own stack later (P7).
new DeliveryTrackerStack(app, "DeliveryTracker-dev", new DeliveryTrackerStackProps
{
    EnvironmentName = "dev",
    Env = new Amazon.CDK.Environment
    {
        Account = System.Environment.GetEnvironmentVariable("CDK_DEFAULT_ACCOUNT"),
        Region = "eu-central-1",
    },
});

app.Synth();
