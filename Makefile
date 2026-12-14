IMAGE ?= fitnessclub:local
PORT ?= 5080
API_URL ?= http://localhost:$(PORT)
export IMAGE PORT API_URL

.PHONY: help up stop build run test check image run-image openapi

help:
	@echo "make up | stop | build | run | test | check | image | run-image | openapi"
	@echo "Options: PORT=5080 IMAGE=fitnessclub:local API_URL=http://localhost:5080"

up:
	sh deployments/compose.sh up -d --wait --wait-timeout 90

stop:
	sh deployments/compose.sh stop

build:
	sh deployments/build.sh

run: up
	dotnet run --project WebApi --urls http://localhost:$(PORT)

test: up
	dotnet test

check: up
	sh deployments/verify.sh

image:
	docker build -f deployments/Dockerfile -t "$(IMAGE)" .

run-image: up image
	sh deployments/run-image.sh

openapi:
	sh deployments/openapi.sh
