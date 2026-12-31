using Amazon.CDK;
using Amazon.CDK.AWS.CloudFront;
using Amazon.CDK.AWS.CloudFront.Origins;
using Amazon.CDK.AWS.DSQL;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.Lambda;
using Amazon.CDK.AWS.Logs;
using Amazon.CDK.AWS.S3;
using Amazon.CDK.AWS.S3.Deployment;
using Amazon.CDK.AWS.Apigatewayv2;
using Amazon.CDK.AwsApigatewayv2Integrations;
using Constructs;
using Distribution = Amazon.CDK.AWS.CloudFront.Distribution;
using Function = Amazon.CDK.AWS.Lambda.Function;
using FunctionProps = Amazon.CDK.AWS.Lambda.FunctionProps;

namespace DeliveryTracker.Infra;

public class DeliveryTrackerStackProps : StackProps
{
    public required string EnvironmentName { get; init; }
}

/// <summary>
/// Everything the app needs on AWS, pay-per-use only (no servers, no NAT, no VPC):
///   visitors → CloudFront (HTTPS) ─┬─ /*       → private S3 bucket (web pages)
///                                  └─ /api/*   → API Gateway HTTP API (throttled) → Lambda (.NET 10, arm64) → Aurora DSQL
/// The Lambda signs in to DSQL with its own IAM role as the limited database role "app" (no password).
/// </summary>
public class DeliveryTrackerStack : Stack
{
    public DeliveryTrackerStack(Construct scope, string id, DeliveryTrackerStackProps props) : base(scope, id, props)
    {
        var isProd = props.EnvironmentName == "prod";
        Tags.SetTag("Project", "DeliveryTracker");
        Tags.SetTag("Environment", props.EnvironmentName);

        // ---------- database ----------
        var cluster = new CfnCluster(this, "Database", new CfnClusterProps
        {
            DeletionProtectionEnabled = isProd,
        });
        cluster.ApplyRemovalPolicy(isProd ? RemovalPolicy.RETAIN : RemovalPolicy.DESTROY);
        var dbEndpoint = $"{cluster.AttrIdentifier}.dsql.{Region}.on.aws";
        var setupKeyParameter = $"/delivery-tracker/{props.EnvironmentName}/setup-key";

        // ---------- API (Lambda) ----------
        var logGroup = new LogGroup(this, "ApiLogs", new LogGroupProps
        {
            Retention = RetentionDays.ONE_MONTH,
            RemovalPolicy = RemovalPolicy.DESTROY,
        });

        var api = new Function(this, "Api", new FunctionProps
        {
            Runtime = new Runtime("dotnet10", RuntimeFamily.DOTNET_CORE),
            Architecture = Architecture.ARM_64,
            Handler = "DeliveryTracker.Api", // ASP.NET Core app with Lambda hosting
            Code = Code.FromAsset("../../publish/api"),
            MemorySize = 1024,
            Timeout = Duration.Seconds(29),
            LogGroup = logGroup,
            Description = $"Delivery Tracker API ({props.EnvironmentName})",
            Environment = new Dictionary<string, string>
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Production",
                ["Database__Provider"] = "Dsql",
                ["Database__DsqlEndpoint"] = dbEndpoint,
                ["Database__DsqlUser"] = "app",
                ["Setup__KeyParameter"] = setupKeyParameter,
            },
        });

        // Sign in to the database as "app" only (not admin)
        api.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
        {
            Actions = ["dsql:DbConnect"],
            Resources = [cluster.AttrResourceArn],
        }));

        // One-time first-admin key (SSM Parameter Store, encrypted, free): the API creates it, reads it, deletes it after use
        api.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
        {
            Actions = ["ssm:GetParameter", "ssm:PutParameter", "ssm:DeleteParameter"],
            Resources = [$"arn:{Partition}:ssm:{Region}:{Account}:parameter{setupKeyParameter}"],
        }));

        var httpApi = new HttpApi(this, "HttpApi", new HttpApiProps
        {
            ApiName = $"delivery-tracker-{props.EnvironmentName}",
            DefaultIntegration = new HttpLambdaIntegration("Lambda", api),
        });

        // Limits against abuse and runaway bills: 20 requests/second, bursts up to 50.
        var stage = (CfnStage)httpApi.DefaultStage!.Node.DefaultChild!;
        stage.DefaultRouteSettings = new CfnStage.RouteSettingsProperty
        {
            ThrottlingRateLimit = 20,
            ThrottlingBurstLimit = 50,
        };

        // ---------- web pages + one HTTPS address for both ----------
        var site = new Bucket(this, "Web", new BucketProps
        {
            BlockPublicAccess = BlockPublicAccess.BLOCK_ALL,
            Encryption = BucketEncryption.S3_MANAGED,
            EnforceSSL = true,
            RemovalPolicy = isProd ? RemovalPolicy.RETAIN : RemovalPolicy.DESTROY,
            AutoDeleteObjects = !isProd,
        });

        var apiHost = Fn.Select(2, Fn.Split("/", httpApi.ApiEndpoint)); // https://<id>.execute-api... → <id>.execute-api...

        // The React app has its own routes (/orders, /settings, ...): any path without a file extension gets index.html.
        // Only for the web pages; /api/* is untouched.
        var spaRoutes = new Amazon.CDK.AWS.CloudFront.Function(this, "SpaRoutes", new Amazon.CDK.AWS.CloudFront.FunctionProps
        {
            Runtime = FunctionRuntime.JS_2_0,
            Comment = "Delivery Tracker: app routes to index.html",
            Code = FunctionCode.FromInline(
                "function handler(event) { var r = event.request; if (r.uri.indexOf('.') === -1) { r.uri = '/index.html'; } return r; }"),
        });

        var cdn = new Distribution(this, "Cdn", new DistributionProps
        {
            Comment = $"Delivery Tracker ({props.EnvironmentName})",
            DefaultRootObject = "index.html",
            PriceClass = PriceClass.PRICE_CLASS_100,
            MinimumProtocolVersion = SecurityPolicyProtocol.TLS_V1_2_2021,
            DefaultBehavior = new BehaviorOptions
            {
                Origin = S3BucketOrigin.WithOriginAccessControl(site),
                ViewerProtocolPolicy = ViewerProtocolPolicy.REDIRECT_TO_HTTPS,
                ResponseHeadersPolicy = ResponseHeadersPolicy.SECURITY_HEADERS,
                FunctionAssociations =
                [
                    new FunctionAssociation { Function = spaRoutes, EventType = FunctionEventType.VIEWER_REQUEST },
                ],
            },
            AdditionalBehaviors = new Dictionary<string, IBehaviorOptions>
            {
                ["/api/*"] = new BehaviorOptions
                {
                    Origin = new HttpOrigin(apiHost, new HttpOriginProps { ProtocolPolicy = OriginProtocolPolicy.HTTPS_ONLY }),
                    ViewerProtocolPolicy = ViewerProtocolPolicy.HTTPS_ONLY,
                    AllowedMethods = AllowedMethods.ALLOW_ALL,
                    CachePolicy = CachePolicy.CACHING_DISABLED,
                    OriginRequestPolicy = OriginRequestPolicy.ALL_VIEWER_EXCEPT_HOST_HEADER,
                    ResponseHeadersPolicy = ResponseHeadersPolicy.SECURITY_HEADERS,
                },
            },
        });

        new BucketDeployment(this, "WebFiles", new BucketDeploymentProps
        {
            Sources = [Source.Asset("../../web/dist")],
            DestinationBucket = site,
            Distribution = cdn,
            DistributionPaths = ["/*"],
        });

        // ---------- outputs used by the deploy workflow ----------
        _ = new CfnOutput(this, "SiteUrl", new CfnOutputProps { Value = $"https://{cdn.DistributionDomainName}" });
        _ = new CfnOutput(this, "DsqlEndpoint", new CfnOutputProps { Value = dbEndpoint });
        _ = new CfnOutput(this, "ApiRoleArn", new CfnOutputProps { Value = api.Role!.RoleArn });
        _ = new CfnOutput(this, "ApiFunctionName", new CfnOutputProps { Value = api.FunctionName });
        _ = new CfnOutput(this, "ClusterIdentifier", new CfnOutputProps { Value = cluster.AttrIdentifier });
        _ = new CfnOutput(this, "SetupKeyParameter", new CfnOutputProps { Value = setupKeyParameter });
    }
}
