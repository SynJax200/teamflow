@description('Unique suffix used for globally unique resource names.')
@minLength(13)
param resourceSuffix string = uniqueString(subscription().subscriptionId, resourceGroup().id, 'teamflow')

@description('Azure region for the deployment.')
param location string = resourceGroup().location

@description('Image tag shared by the API, Notifications, and Web Container Apps.')
param imageTag string = 'latest'

@description('Public HTTPS URL of the web app or custom domain. Update this from the webFqdn output and redeploy after initial creation.')
param webBaseUrl string

@secure()
@minLength(16)
@description('PostgreSQL flexible-server administrator password. Use at least 16 random characters.')
param sqlAdminPassword string

@secure()
@minLength(32)
@description('HMAC JWT signing key containing at least 32 bytes of random material.')
param jwtSigningKey string

@secure()
@minLength(32)
@description('Shared API key required by the Notifications gRPC service.')
param grpcApiKey string

@description('SMTP hostname or IP reachable through the Container Apps environment egress.')
param smtpHost string

@description('SMTP port. Use 587 for STARTTLS or 465 only when the provider supports implicit TLS.')
param smtpPort int = 587

@description('Enable SMTP STARTTLS. Keep this false only for a trusted local development relay.')
param smtpUseStartTls bool = true

@description('SMTP authentication username. Leave empty only for an unauthenticated relay.')
param smtpUsername string = ''

@secure()
@description('SMTP authentication password.')
param smtpPassword string = ''

@description('From address used for invitation and password-reset email.')
param smtpFrom string = 'no-reply@teamflow.example.com'

@description('Maximum API replicas. Keep this at one until SignalR and the export queue are made scale-safe.')
param apiMaxReplicas int = 1

var names = {
  vnet: 'tf-vnet'
  acaSubnet: 'tf-aca'
  privateEndpointSubnet: 'tf-private-endpoints'
  postgresSubnet: 'tf-postgres'
  acaEnvironment: 'tf-env'
  acr: 'tf${resourceSuffix}'
  storage: 'tf${resourceSuffix}'
  keyVault: 'tf-kv-${resourceSuffix}'
  postgres: 'tf-pg-${resourceSuffix}'
  api: 'tf-api-${resourceSuffix}'
  notifications: 'tf-notify-${resourceSuffix}'
  web: 'tf-web-${resourceSuffix}'
  apiIdentity: 'tf-api-identity'
  notificationsIdentity: 'tf-notify-identity'
  webIdentity: 'tf-web-identity'
  logAnalytics: 'tf-logs-${resourceSuffix}'
  blobContainer: 'teamflow-private'
  fileShare: 'teamflow-dp-keys'
}

var tags = {
  application: 'TeamFlow'
  managedBy: 'Bicep'
}

resource publicIp 'Microsoft.Network/publicIPAddresses@2024-05-01' = {
  name: 'tf-egress-ip'
  location: location
  tags: tags
  sku: {
    name: 'Standard'
  }
  properties: {
    publicIPAllocationMethod: 'Static'
  }
}

resource natGateway 'Microsoft.Network/natGateways@2024-05-01' = {
  name: 'tf-egress-nat'
  location: location
  tags: tags
  sku: {
    name: 'Standard'
  }
  properties: {
    publicIpAddresses: [
      {
        id: publicIp.id
      }
    ]
    idleTimeoutInMinutes: 10
  }
}

resource vnet 'Microsoft.Network/virtualNetworks@2024-05-01' = {
  name: names.vnet
  location: location
  tags: tags
  properties: {
    addressSpace: {
      addressPrefixes: [
        '10.42.0.0/16'
      ]
    }
    subnets: [
      {
        name: names.acaSubnet
        properties: {
          addressPrefix: '10.42.0.0/23'
          delegations: [
            {
              name: 'container-apps'
              properties: {
                serviceName: 'Microsoft.App/environments'
              }
            }
          ]
          natGateway: {
            id: natGateway.id
          }
        }
      }
      {
        name: names.privateEndpointSubnet
        properties: {
          addressPrefix: '10.42.2.0/24'
          privateEndpointNetworkPolicies: 'Disabled'
        }
      }
      {
        name: names.postgresSubnet
        properties: {
          addressPrefix: '10.42.3.0/24'
          delegations: [
            {
              name: 'postgres-flexible-server'
              properties: {
                serviceName: 'Microsoft.DBforPostgreSQL/flexibleServers'
              }
            }
          ]
        }
      }
    ]
  }
}

resource postgresDnsZone 'Microsoft.Network/privateDnsZones@2024-06-01' = {
  name: 'privatelink.postgres.database.azure.com'
  location: 'global'
  tags: tags
}

resource postgresDnsLink 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2024-06-01' = {
  parent: postgresDnsZone
  name: 'tf-postgres-link'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: {
      id: vnet.id
    }
  }
}

resource acr 'Microsoft.ContainerRegistry/registries@2025-04-01' = {
  name: names.acr
  location: location
  tags: tags
  sku: {
    name: 'Premium'
  }
  properties: {
    adminUserEnabled: false
    anonymousPullEnabled: false
    publicNetworkAccess: 'Disabled'
    dataEndpointEnabled: false
  }
}

resource storage 'Microsoft.Storage/storageAccounts@2024-01-01' = {
  name: names.storage
  location: location
  tags: tags
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: true
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    publicNetworkAccess: 'Disabled'
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2024-01-01' = {
  parent: storage
  name: 'default'
}

resource blobContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2024-01-01' = {
  parent: blobService
  name: names.blobContainer
  properties: {
    publicAccess: 'None'
  }
}

resource fileService 'Microsoft.Storage/storageAccounts/fileServices@2024-01-01' = {
  parent: storage
  name: 'default'
}

resource dpFileShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2024-01-01' = {
  parent: fileService
  name: names.fileShare
  properties: {
    shareQuota: 5
  }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: names.keyVault
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    publicNetworkAccess: 'Disabled'
    networkAcls: {
      defaultAction: 'Deny'
      bypass: 'AzureServices'
    }
  }
}

resource jwtSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'jwt-signing-key'
  properties: {
    value: jwtSigningKey
  }
}

resource grpcSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'grpc-notification-key'
  properties: {
    value: grpcApiKey
  }
}

resource smtpSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'smtp-password'
  properties: {
    value: smtpPassword
  }
}

var privateEndpointDefinitions = [
  {
    name: 'tf-blob-pe'
    #disable-next-line no-hardcoded-env-urls
    zoneName: 'privatelink.blob.core.windows.net'
    targetId: storage.id
    groupIds: ['blob']
  }
  {
    name: 'tf-file-pe'
    #disable-next-line no-hardcoded-env-urls
    zoneName: 'privatelink.file.core.windows.net'
    targetId: storage.id
    groupIds: ['file']
  }
  {
    name: 'tf-vault-pe'
    zoneName: 'privatelink.vaultcore.azure.net'
    targetId: keyVault.id
    groupIds: ['vault']
  }
  {
    name: 'tf-acr-pe'
    zoneName: 'privatelink.azurecr.io'
    targetId: acr.id
    groupIds: ['registry']
  }
]

resource privateDnsZones 'Microsoft.Network/privateDnsZones@2024-06-01' = [for definition in privateEndpointDefinitions: {
  name: definition.zoneName
  location: 'global'
  tags: tags
}]

resource privateDnsLinks 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2024-06-01' = [for (definition, index) in privateEndpointDefinitions: {
  parent: privateDnsZones[index]
  name: 'tf-link'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: {
      id: vnet.id
    }
  }
}]

resource privateEndpoints 'Microsoft.Network/privateEndpoints@2024-05-01' = [for definition in privateEndpointDefinitions: {
  name: definition.name
  location: location
  tags: tags
  properties: {
    subnet: {
      id: '${vnet.id}/subnets/${names.privateEndpointSubnet}'
    }
    privateLinkServiceConnections: [
      {
        name: '${definition.name}-connection'
        properties: {
          privateLinkServiceId: definition.targetId
          groupIds: definition.groupIds
        }
      }
    ]
  }
}]

resource privateDnsZoneGroups 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2024-05-01' = [for (definition, index) in privateEndpointDefinitions: {
  parent: privateEndpoints[index]
  name: 'default'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'default'
        properties: {
          privateDnsZoneId: privateDnsZones[index].id
        }
      }
    ]
  }
}]

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: names.logAnalytics
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

resource managedEnvironment 'Microsoft.App/managedEnvironments@2025-01-01' = {
  name: names.acaEnvironment
  location: location
  tags: tags
  properties: {
    vnetConfiguration: {
      infrastructureSubnetId: '${vnet.id}/subnets/${names.acaSubnet}'
      internal: false
    }
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

resource dpStorage 'Microsoft.App/managedEnvironments/storages@2025-01-01' = {
  parent: managedEnvironment
  name: 'dp-keys'
  properties: {
    azureFile: {
      accountName: storage.name
      shareName: dpFileShare.name
      accountKey: storage.listKeys().keys[0].value
      accessMode: 'ReadWrite'
    }
  }
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: names.postgres
  location: location
  tags: tags
  sku: {
    name: 'Standard_B1ms'
    tier: 'Burstable'
  }
  properties: {
    version: '17'
    administratorLogin: 'teamflowadmin'
    administratorLoginPassword: sqlAdminPassword
    storage: {
      storageSizeGB: 32
      autoGrow: 'Enabled'
    }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      mode: 'Disabled'
    }
    network: {
      delegatedSubnetResourceId: '${vnet.id}/subnets/${names.postgresSubnet}'
      privateDnsZoneArmResourceId: postgresDnsZone.id
      publicNetworkAccess: 'Disabled'
    }
    authConfig: {
      passwordAuth: 'Enabled'
      activeDirectoryAuth: 'Disabled'
    }
  }
}

resource postgresDatabase 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: postgres
  name: 'teamflow'
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: names.apiIdentity
  location: location
  tags: tags
}

resource notificationsIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: names.notificationsIdentity
  location: location
  tags: tags
}

resource webIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: names.webIdentity
  location: location
  tags: tags
}

resource acrApiPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(acr.id, apiIdentity.id, 'acr-pull')
  scope: acr
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource acrNotificationsPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(acr.id, notificationsIdentity.id, 'acr-pull')
  scope: acr
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
    principalId: notificationsIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource acrWebPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(acr.id, webIdentity.id, 'acr-pull')
  scope: acr
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
    principalId: webIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource apiKeyVaultSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, apiIdentity.id, 'key-vault-secrets')
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource notificationsKeyVaultSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, notificationsIdentity.id, 'key-vault-secrets')
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: notificationsIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource apiStorageData 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, apiIdentity.id, 'blob-data')
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'ba92f5b4-2d11-453d-a403-e96b0029c9fe')
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

var postgresConnection = 'Host=${postgres.properties.fullyQualifiedDomainName};Database=teamflow;Username=teamflowadmin;Password=${sqlAdminPassword};SSL Mode=VerifyFull;Trust Server Certificate=false'
var storageConnection = 'DefaultEndpointsProtocol=https;AccountName=${storage.name};AccountKey=${storage.listKeys().keys[0].value};EndpointSuffix=${environment().suffixes.storage}'

resource notifications 'Microsoft.App/containerApps@2025-01-01' = {
  name: names.notifications
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${notificationsIdentity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: managedEnvironment.id
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: [
        {
          name: 'grpc-api-key'
          keyVaultUrl: '${keyVault.properties.vaultUri}secrets/${grpcSecret.name}'
          identity: notificationsIdentity.id
        }
        {
          name: 'smtp-password'
          keyVaultUrl: '${keyVault.properties.vaultUri}secrets/${smtpSecret.name}'
          identity: notificationsIdentity.id
        }
      ]
      registries: [
        {
          server: acr.properties.loginServer
          identity: notificationsIdentity.id
        }
      ]
      ingress: {
        external: false
        targetPort: 8080
        transport: 'http2'
        allowInsecure: true
      }
    }
    template: {
      containers: [
        {
          name: 'notifications'
          image: '${acr.properties.loginServer}/teamflow-notifications:${imageTag}'
          env: [
            {
              name: 'ASPNETCORE_ENVIRONMENT'
              value: 'Production'
            }
            {
              name: 'Grpc__ApiKey'
              secretRef: 'grpc-api-key'
            }
            {
              name: 'Smtp__Host'
              value: smtpHost
            }
            {
              name: 'Smtp__Port'
              value: string(smtpPort)
            }
            {
              name: 'Smtp__UseStartTls'
              value: string(smtpUseStartTls)
            }
            {
              name: 'Smtp__Username'
              value: smtpUsername
            }
            {
              name: 'Smtp__Password'
              secretRef: 'smtp-password'
            }
            {
              name: 'Smtp__From'
              value: smtpFrom
            }
          ]
          probes: [
            {
              type: 'Readiness'
              httpGet: {
                path: '/health/live'
                port: 8081
                scheme: 'HTTP'
              }
              periodSeconds: 10
            }
          ]
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
        }
      ]
      scale: {
        minReplicas: 1
        maxReplicas: 1
      }
    }
  }
}

resource api 'Microsoft.App/containerApps@2025-01-01' = {
  name: names.api
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${apiIdentity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: managedEnvironment.id
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: [
        {
          name: 'postgres-connection'
          value: postgresConnection
        }
        {
          name: 'jwt-signing-key'
          keyVaultUrl: '${keyVault.properties.vaultUri}secrets/${jwtSecret.name}'
          identity: apiIdentity.id
        }
        {
          name: 'grpc-api-key'
          keyVaultUrl: '${keyVault.properties.vaultUri}secrets/${grpcSecret.name}'
          identity: apiIdentity.id
        }
        {
          name: 'blob-connection'
          value: storageConnection
        }
      ]
      registries: [
        {
          server: acr.properties.loginServer
          identity: apiIdentity.id
        }
      ]
      ingress: {
        external: false
        targetPort: 8080
        transport: 'auto'
        allowInsecure: true
      }
    }
    template: {
      containers: [
        {
          name: 'api'
          image: '${acr.properties.loginServer}/teamflow-api:${imageTag}'
          env: [
        {
          name: 'ASPNETCORE_ENVIRONMENT'
          value: 'Production'
        }
        {
          name: 'ConnectionStrings__Postgres'
          secretRef: 'postgres-connection'
        }
        {
          name: 'Jwt__SigningKey'
          secretRef: 'jwt-signing-key'
        }
        {
          name: 'Cors__AllowedOrigins__0'
          value: webBaseUrl
        }
        {
          name: 'Web__BaseUrl'
          value: webBaseUrl
        }
        {
          name: 'FileStorage__Provider'
          value: 'AzureBlob'
        }
        {
          name: 'FileStorage__ConnectionString'
          secretRef: 'blob-connection'
        }
        {
          name: 'FileStorage__ContainerName'
          value: names.blobContainer
        }
        {
          name: 'GrpcNotifications__Address'
          value: 'http://${notifications.properties.configuration.ingress.fqdn}:8080'
        }
        {
          name: 'GrpcNotifications__ApiKey'
          secretRef: 'grpc-api-key'
        }
        {
          name: 'DataProtection__KeysDirectory'
          value: '/app/storage/dp-keys'
        }
        {
          name: 'Database__AutoMigrate'
          value: 'false'
        }
        {
          name: 'Seed__Enabled'
          value: 'false'
        }
        {
          name: 'EmailOutbox__PollIntervalSeconds'
          value: '10'
        }
        {
          name: 'EmailOutbox__BatchSize'
          value: '20'
        }
        {
          name: 'EmailOutbox__MaxAttempts'
          value: '5'
        }
          ]
          probes: [
            {
              type: 'Readiness'
              httpGet: {
                path: '/health/ready'
                port: 8080
                scheme: 'HTTP'
              }
              periodSeconds: 10
              failureThreshold: 5
            }
          ]
          resources: {
            cpu: json('1')
            memory: '2Gi'
          }
          volumeMounts: [
            {
              volumeName: 'dp-keys'
              mountPath: '/app/storage/dp-keys'
            }
          ]
        }
      ]
      volumes: [
        {
          name: 'dp-keys'
          storageType: 'AzureFile'
          storageName: dpStorage.name
        }
      ]
      scale: {
        minReplicas: 1
        maxReplicas: apiMaxReplicas
      }
    }
  }
}

resource web 'Microsoft.App/containerApps@2025-01-01' = {
  name: names.web
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${webIdentity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: managedEnvironment.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [
        {
          server: acr.properties.loginServer
          identity: webIdentity.id
        }
      ]
      ingress: {
        external: true
        targetPort: 80
        transport: 'auto'
        allowInsecure: false
      }
    }
    template: {
      containers: [
        {
          name: 'web'
          image: '${acr.properties.loginServer}/teamflow-web:${imageTag}'
          env: [
            {
              name: 'API_UPSTREAM'
              value: 'https://${api.properties.configuration.ingress.fqdn}'
            }
          ]
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
        }
      ]
      scale: {
        minReplicas: 1
        maxReplicas: 2
      }
    }
  }
}

output webFqdn string = web.properties.configuration.ingress.fqdn
output webUrl string = 'https://${web.properties.configuration.ingress.fqdn}'
output apiFqdn string = api.properties.configuration.ingress.fqdn
output notificationsFqdn string = notifications.properties.configuration.ingress.fqdn
output postgresFqdn string = postgres.properties.fullyQualifiedDomainName
output acrLoginServer string = acr.properties.loginServer
output keyVaultUri string = keyVault.properties.vaultUri
output storageAccountName string = storage.name
output egressPublicIp string = publicIp.properties.ipAddress
