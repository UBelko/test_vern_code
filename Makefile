IMAGE ?= fitnessclub:local
PORT ?= 5080
export IMAGE PORT

.PHONY: help up stop build run test check image run-image

help:
	@echo "make up | stop | build | run | test | check | image | run-image"
	@echo "Options: PORT=5080 IMAGE=fitnessclub:local"

up:
	sh deployments/compose.sh up -d --wait --wait-timeout 90

stop:
	sh deployments/compose.sh stop

build:
	sh deployments/build.sh

run: up
	dotnet run --project WebApi --urls http://localhost:$(PORT)

test:
	dotnet test

check:
	sh deployments/verify.sh

image:
	docker build -f deployments/Dockerfile -t "$(IMAGE)" .

run-image: up image
	sh deployments/run-image.sh
