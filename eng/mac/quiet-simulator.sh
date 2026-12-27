#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Stops the services of iOS that no page of the app needs, in a simulated iPhone that is up:
#
#   eng/mac/quiet-simulator.sh <identifier> <file> &
#
# A new simulated iPhone starts some 260 services at once, which take all of GitHub's Mac, with its three cores
# and 7 GB: its load goes to between 330 and 540, and a call of simctl can then hang for minutes.
#
# The services are processes of the Mac, started by the launchd of the simulated iPhone, whose command line names
# it. This script finds them there and stops the needless ones where they are (SIGSTOP). iOS does not start a
# stopped one again, as it would one that ended. It looks every two seconds while the simulated iPhone comes up,
# and every ten seconds after that, because some start later, for as long as the script that started it lives. It
# adds the number of each process that it stopped to the file.
#
# The shutdown of the simulated iPhone ends the stopped ones too, within seconds. Whoever ends them before it makes
# iOS start them again, and the shutdown then took more than 40 s. So the caller ends only what is left after it.
#
# What goes on: everything that shows, installs or runs an app, types, plays a sound, reads a controller, notifies
# or holds a key. That takes in what the keyboard may ask, such as language models and suggestions: with 15 more
# names below, a page with a text field in use waited for the keyboard without end (run 51986667551). If a page ever
# waits for one of the programs below, take its name out here.
#
# It asks the simulator nothing: right after the boot, when it matters most, simctl does not answer for a minute
# or more. Its calls of ps have a bound. Bash 3.2 (C-0010 section 1).

set -uo pipefail

if [ $# -ne 2 ]; then
    echo "usage: eng/mac/quiet-simulator.sh <identifier> <file for the numbers of the processes>" >&2
    exit 2
fi
device=$1
file=$2

# The programs by name, by what they serve.
needless() {
    cat << 'NAMES'
# Siri, Apple Intelligence and what learns from the user.
agentstored
assistant_cdmd
assistant_service
biomesyncd
callintelligenced
fitnessintelligenced
generativeexperiencesd
imageplaygroundd
intelligenceflowd
intelligenceplatformd
intelligencetasksd
knowledgeconstructiond
mlhostd
mlruntimed
modelmanagerd
peopled
proactiveeventtrackerd
relatived
siriactionsd
siriknowledged
sirittsd
speechmaintenanced
spotlightknowledged
updater
contentlinkingd
toolkitd
voicebankingd
# Search.
corespotlightservice
fileindexerd
hybridsearchd
parsec-fbf
parsecd
searchd
searchtoold
# Photos, music and other media.
assetsd
nebulad
avatarsd
bookdatastored
cloudphotod
mediaanalysisd
mediaanalysisd-service
medialibraryd
mstreamd
musicd
photoanalysisd
ImageConversionService
VideoConversionService
photosface
shazamd
shazameventsd
stickersd
tvremoted
videosubscriptionsd
# iCloud, accounts of a company, and copies between devices.
CloudSettingsSyncAgent
RemoteManagementAgent
SecureBackupDaemon
bird
ckdiscretionaryd
cksharingmanagementd
cloudd
companiond
dataaccessd
mdmd
mdmuserd
teslad
exchangesyncd
icloudmailagent
icloudsubscriptionoptimizerd
itunescloudd
nanobackupd
nanoprefsyncd
nanoregistryd
nanoregistrylaunchd
nanotimekitcompaniond
protectedcloudkeysyncing
rapportd
remotemanagementd
replicatord
companion
revisiond
cloudkeychainproxy3
securityuploadd
storagedatad
syncdefaultsd
wcd
# Shops, games and payment.
amsaccountsd
amsengagementd
amsondevicestoraged
adprivacyd
promotedcontentd
appstorecomponentsd
appstored
businessservicesd
financed
finhealthd
gamed
gamesaved
itunesstored
jetpackassetd
merchantd
passd
adattributiond
# Health and fitness.
activityawardsd
activitysharingd
fitcore
session
fitnesscoachingd
healthappd
healthcontentd
healthd
healtheventsd
healthrecordsd
sensorkitd
sleepd
# Mail, messages, calendar, family and home.
FamilyControlsAgent
ScreenTimeAgent
ScreenTimeSettingsAgent
StatusKitAgent
UsageTrackingAgent
asktod
calaccessd
postersyncd
maild
facetimemessagestored
familycircled
familynotificationd
followupd
homed
homeeventsd
imautomatichistorydeletionagent
imtransferagent
messagesescrowd
progressd
recentsd
remindd
sociallayerd
# Maps, the car, and finding devices.
CarPlayApp
geocorrectiond
mapssyncd
pushdaemon
apsd
carkitd
findmylocated
geoanalyticsd
geod
destinationd
navd
routined
safetycheckd
sosd
# The rest: news, weather, reports, documents of identity, downloads of assets.
passwordbreachd
SafariBookmarksSyncAgent
appleaccounttransparencyd
assetsubscriptiond
coreidvd
diagnosticextensionsd
feedbackd
idcredd
newsd
rtcreportingd
safarifetcherd
tipsd
weatherd
webpushd
NAMES
}
names=$'\n'$(needless)$'\n'

# processes <columns>: macOS has no timeout, and an alarm survives exec.
processes() {
    perl -e 'alarm shift; exec @ARGV' 20 ps -axo "$1"
}

# Stops what is needless and still runs. Sets new to how many those were.
all=0
stop_the_needless() {
    local launchd pid parent state program
    new=0
    launchd=$(processes pid=,args= | awk -v device="$device" '
        !found && index($0, "launchd_sim") && index($0, device) { found = $1 }
        END { print found }')
    [ -n "$launchd" ] || return 0
    while read -r pid parent state program; do
        [ "$parent" = "$launchd" ] || continue
        case "$state" in
            T*) continue ;;
        esac
        case "$names" in
            *$'\n'"${program##*/}"$'\n'*) ;;
            *) continue ;;
        esac
        if kill -STOP "$pid" 2> /dev/null; then
            echo "$pid" >> "$file"
            new=$((new + 1))
        fi
    done < <(processes pid=,ppid=,state=,comm=)
    all=$((all + new))
}

while kill -0 "$PPID" 2> /dev/null; do
    stop_the_needless
    if [ "$new" -gt 0 ]; then
        load=$(sysctl -n vm.loadavg 2> /dev/null)
        echo "quiet-simulator: $new services that no page needs are stopped, $all in all. The load of the Mac: $load"
    fi
    if [ "$SECONDS" -lt 180 ]; then
        sleep 2
    else
        sleep 10
    fi
done
