# DigitalOcean BLR1 baseline (ADR-04). Skeleton only: review sizes and costs (ADR-10) before `terraform apply`.
terraform {
  required_version = ">= 1.6"
  required_providers {
    digitalocean = { source = "digitalocean/digitalocean", version = "~> 2.40" }
  }
}

variable "do_token" {
  type      = string
  sensitive = true
}

variable "env" {
  type    = string
  default = "staging"
}

provider "digitalocean" { token = var.do_token }

locals {
  region = "blr1"
  name   = "itsnearby-${var.env}"
}

resource "digitalocean_vpc" "main" {
  name   = "${local.name}-vpc"
  region = local.region
}

resource "digitalocean_database_cluster" "pg" {
  name                 = "${local.name}-pg"
  engine               = "pg"
  version              = "16"
  size                 = "db-s-1vcpu-1gb"
  region               = local.region
  node_count           = 1
  private_network_uuid = digitalocean_vpc.main.id
}

resource "digitalocean_database_cluster" "valkey" {
  name                 = "${local.name}-valkey"
  engine               = "valkey"
  version              = "8"
  size                 = "db-s-1vcpu-1gb"
  region               = local.region
  node_count           = 1
  private_network_uuid = digitalocean_vpc.main.id
}

resource "digitalocean_spaces_bucket" "media" {
  name   = "${local.name}-media"
  region = local.region
  acl    = "private"
}

# App Platform / Droplets for API, worker and web are added once container images are published from CI.
