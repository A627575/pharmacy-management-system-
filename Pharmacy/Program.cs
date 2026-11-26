using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---- JWT settings -------------------------------------------------------------------------------
// The secret is NOT kept in appsettings.json any more (that file goes to GitHub).
// To use your own secret, set "JWT:Secret" in User Secrets or an environment variable.
// Otherwise a random secret is created once and kept in App_Data/jwt-secret.key (this folder is not pushed to GitHub).
if (string.IsNullOrWhiteSpace(builder.Configuration["JWT:Secret"]))
{
    var dataDir = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
    Directory.CreateDirectory(dataDir);
    var keyFile = Path.Combine(dataDir, "jwt-secret.key");
    if (!File.Exists(keyFile))
        File.WriteAllText(keyFile, Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)));
    builder.Configuration["JWT:Secret"] = File.ReadAllText(keyFile).Trim();
}
if (string.IsNullOrWhiteSpace(builder.Configuration["JWT:ValidIssuer"])) builder.Configuration["JWT:ValidIssuer"] = "PharmacyApi";
if (string.IsNullOrWhiteSpace(builder.Configuration["JWT:ValidAudience"])) builder.Configuration["JWT:ValidAudience"] = "PharmacyApp";

// Add services to the container.
builder.Services.AddControllers().AddNewtonsoftJson(options =>
{
    options.SerializerSettings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Version = "v1",
        Title = "Pharmacy Managment System",
        Description = "A comprehensive Pharmacy Management System built with ASP.NET Core," +
                      " Entity Framework Core, JWT authentication, and other modern technologies to facilitate the" +
                      " management of medicines, categories, patients, and requests.\r\n\r\n",

        TermsOfService = new Uri("https://www.google.com"),
        Contact = new OpenApiContact
        {
            Name = "Andrew",
            Email = "Andrewayman1000@gmail.com",
            Url = new Uri("https://github.com/andrewayyman"),
        }
    });

    // JWT Bearer support in Swagger (Authorize button)
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste only the JWT token (no need to type Bearer)"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] { }
        }
    });
});



// Add DB
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<PharmacyDbContext>(options =>
    options.UseSqlServer(connectionString));


// Add Identity
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<PharmacyDbContext>()
    .AddDefaultTokenProviders();


// Config Identity
builder.Services.Configure<IdentityOptions>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.SignIn.RequireConfirmedEmail = false;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
});

// Add Repositories
builder.Services.AddScoped(typeof(IDataRepo<>), typeof(DataRepo<>));

// Automatic daily database backup
builder.Services.AddHostedService<Pharmacy.Services.DailyBackupService>();

// Add Authentication and JwtBearer
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {

        options.SaveToken = true;
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters()
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidIssuer = builder.Configuration["JWT:ValidIssuer"],
            ValidAudience = builder.Configuration["JWT:ValidAudience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["JWT:Secret"]))
        };
    });

var app = builder.Build();
    using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PharmacyDbContext>();
    db.Database.Migrate();

    // make sure every role exists (ADMIN, PATIENT, PHARMACIST, CASHIER)
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var roleName in new[] { StaticUserRoles.ADMIN, StaticUserRoles.PATIENT, StaticUserRoles.PHARMACIST, StaticUserRoles.CASHIER, StaticUserRoles.INVENTORY, StaticUserRoles.ACCOUNTANT })
    {
        if (!await roleManager.RoleExistsAsync(roleName))
            await roleManager.CreateAsync(new IdentityRole(roleName));
    }

    // first start on a new computer: create the first ADMIN so you can log in (change this password after login!)
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    if ((await userManager.GetUsersInRoleAsync(StaticUserRoles.ADMIN)).Count == 0)
    {
        var adminName = builder.Configuration["Seed:AdminUserName"] ?? "admin";
        var adminPass = builder.Configuration["Seed:AdminPassword"] ?? "Admin@12345";
        var adminUser = await userManager.FindByNameAsync(adminName);
        if (adminUser == null)
        {
            adminUser = new ApplicationUser
            {
                FirstName = "Shop",
                LastName = "Admin",
                UserName = adminName,
                Email = adminName + "@pharmacy.local",
                Address = "-",
                Phone = "0300-0000000",
                SecurityStamp = Guid.NewGuid().ToString(),
            };
            var made = await userManager.CreateAsync(adminUser, adminPass);
            if (!made.Succeeded)
                app.Logger.LogError("Could not create the first admin: {Errors}", string.Join("; ", made.Errors.Select(e => e.Description)));
        }
        if (adminUser.Id != null && !await userManager.IsInRoleAsync(adminUser, StaticUserRoles.ADMIN))
        {
            await userManager.AddToRoleAsync(adminUser, StaticUserRoles.ADMIN);
            app.Logger.LogWarning("First ADMIN is ready. User name: {User}  (password is Seed:AdminPassword, default Admin@12345). Change it after the first login.", adminName);
        }
    }
}

// CORS: the UI is served by this same app, so no other website needs access.
// Only if you run the UI from somewhere else (for example Live Server), list its address in appsettings.json -> "Cors": { "Origins": [ "http://127.0.0.1:5500" ] }
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
if (corsOrigins.Length > 0)
{
    app.UseCors(options => options.WithOrigins(corsOrigins).AllowAnyMethod().AllowAnyHeader());
}

// Configure the HTTP request pipeline.
if ( app.Environment.IsDevelopment() )
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
// the browser must always check for a newer app.js / app.css, so an update is never hidden by an old cached copy
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["Cache-Control"] = "no-cache, must-revalidate";
    }
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
